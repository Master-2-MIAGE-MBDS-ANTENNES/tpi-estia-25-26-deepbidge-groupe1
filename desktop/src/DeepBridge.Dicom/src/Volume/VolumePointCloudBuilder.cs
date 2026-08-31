using System.Numerics;
using DeepBridge.Dicom.Imaging;
using DeepBridge.Dicom.Models;

namespace DeepBridge.Dicom.Volume;

// One point per pixel above the threshold, from windowed DICOM slices. Knows nothing of GL:
// testable headless, rendering lives in DeepBridge.Desktop.
//
// Voxels are placed from the geometry the slices carry, not from their index in the array, so
// axial, sagittal, coronal and oblique series all land the same way up.
public static class VolumePointCloudBuilder
{
    /// <summary>Upper bound used by the original coarse preview.</summary>
    public const long DefaultPointBudget = 4_000_000;

    public static VolumePointCloud Build(
        DicomMetadata[] slices,
        int minSlice,
        int maxSlice,
        byte intensityThreshold = 40,
        int pixelStride = 2,
        int? windowWidth = null,
        int? windowCenter = null,
        bool preserveAllVoxels = false,
        IReadOnlyList<VolumeMask>? masks = null,
        long? pointBudget = DefaultPointBudget,
        CancellationToken cancellationToken = default)
    {
        if (slices.Length == 0)
        {
            throw new ArgumentException("slices must not be empty.", nameof(slices));
        }

        minSlice = Math.Clamp(minSlice, 0, slices.Length - 1);
        maxSlice = Math.Clamp(maxSlice, minSlice, slices.Length - 1);
        pixelStride = Math.Max(1, pixelStride);

        var first = slices[minSlice];
        int sliceCount = maxSlice - minSlice + 1;

        if (pointBudget is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pointBudget), "pointBudget must be positive or null.");
        }

        // Increase the stride before allocation when a quality profile has a budget. A null
        // budget is the explicit maximum-quality mode: one DICOM pixel becomes one point.
        long SampledPointCount(int stride) =>
            (long)sliceCount
            * ((first.Rows + stride - 1) / stride)
            * ((first.Columns + stride - 1) / stride);

        while (pointBudget is { } budget && SampledPointCount(pixelStride) > budget)
        {
            pixelStride++;
        }

        long sampledPointCount = SampledPointCount(pixelStride);
        if (sampledPointCount > int.MaxValue / 3)
        {
            throw new InvalidOperationException(
                $"The selected quality would create {sampledPointCount:N0} points, which exceeds the renderer capacity.");
        }

        int capacity = (int)sampledPointCount;
        var positions = new List<float>(capacity * 3);
        var intensities = new List<float>(capacity);
        var hounsfieldValues = new List<float>(capacity);
        var sliceCoordinates = new List<float>(capacity);
        var carotidPositions = new List<float>();
        var carotidSliceCoordinates = new List<float>();
        var maskBySlice = masks?.ToDictionary(mask => mask.SliceIndex);

        for (int index = minSlice; index <= maxSlice; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var slice = slices[index];
            var hounsfield = DicomWindowRenderer.ConvertToHounsfieldValues(slice);
            var grayscale = DicomWindowRenderer.WindowHounsfieldValues(
                hounsfield,
                Math.Max(1, windowWidth ?? slice.WindowWidth),
                windowCenter ?? slice.WindowCenter);
            var geometry = SliceGeometry.For(slice, index - minSlice, sliceCount);

            for (int row = 0; row < slice.Rows; row += pixelStride)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int rowOffset = row * slice.Columns;
                for (int column = 0; column < slice.Columns; column += pixelStride)
                {
                    byte intensity = grayscale[rowOffset + column];
                    if (!preserveAllVoxels && intensity < intensityThreshold)
                    {
                        continue;
                    }

                    var (x, y, z) = geometry.Locate(slice, row, column);
                    positions.Add(x);
                    positions.Add(y);
                    positions.Add(z);
                    intensities.Add(intensity / 255f);
                    hounsfieldValues.Add(hounsfield[rowOffset + column]);
                    sliceCoordinates.Add(index);
                }
            }

            if (maskBySlice?.GetValueOrDefault(index) is { } volumeMask)
            {
                for (int maskRow = 0; maskRow < volumeMask.Height; maskRow++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    for (int maskColumn = 0; maskColumn < volumeMask.Width; maskColumn++)
                    {
                        if (!volumeMask.Contains(maskColumn, maskRow))
                        {
                            continue;
                        }

                        int row = Math.Clamp((int)((maskRow + 0.5) * slice.Rows / volumeMask.Height), 0, slice.Rows - 1);
                        int column = Math.Clamp((int)((maskColumn + 0.5) * slice.Columns / volumeMask.Width), 0, slice.Columns - 1);
                        var (x, y, z) = geometry.Locate(slice, row, column);
                        carotidPositions.Add(x);
                        carotidPositions.Add(y);
                        carotidPositions.Add(z);
                        carotidSliceCoordinates.Add(index);
                    }
                }
            }
        }

        var transform = FitInUnitCube(positions);
        ApplyTransform(carotidPositions, transform);
        return new VolumePointCloud(
            positions.ToArray(), intensities.ToArray(), hounsfieldValues.ToArray(),
            sliceCoordinates.ToArray(), carotidPositions.ToArray(),
            carotidSliceCoordinates.ToArray(), transform, pixelStride);
    }

    /// <summary>
    /// Places the pixels of one slice in render space: X to the patient's left, Y towards the
    /// head, Z towards the viewer.
    /// </summary>
    /// <remarks>
    /// DICOM patient space is LPS (+X left, +Y posterior, +Z superior) and is defined against
    /// the patient, not the acquisition. Y and Z are swapped to put the head up, and one of them
    /// negated: swapping two axes alone mirrors the volume, and left/right is not cosmetic when
    /// the whole point is telling one carotid from the other.
    /// </remarks>
    private readonly struct SliceGeometry
    {
        private readonly double[]? _origin;
        private readonly double[]? _rowAxis;
        private readonly double[]? _columnAxis;
        private readonly float _fallbackDepth;

        private SliceGeometry(double[]? origin, double[]? rowAxis, double[]? columnAxis, float fallbackDepth)
        {
            _origin = origin;
            _rowAxis = rowAxis;
            _columnAxis = columnAxis;
            _fallbackDepth = fallbackDepth;
        }

        public static SliceGeometry For(DicomMetadata slice, int positionInRange, int sliceCount)
        {
            // Without both tags the slice carries no 3D geometry: stack by index instead, which
            // is correct for a transverse series and honestly wrong for anything else.
            if (slice.ImageOrientationPatient is not { Length: 6 } orientation
                || slice.ImagePositionPatient is not { Length: 3 } origin)
            {
                float depth = sliceCount > 1 ? (float)positionInRange / (sliceCount - 1) : 0f;
                return new SliceGeometry(null, null, null, depth);
            }

            return new SliceGeometry(origin, orientation[..3], orientation[3..], 0f);
        }

        public (float X, float Y, float Z) Locate(DicomMetadata slice, int row, int column)
        {
            if (_origin is null || _rowAxis is null || _columnAxis is null)
            {
                double columnSpacing = slice.PixelSpacingColumn ?? 1.0;
                double rowSpacing = slice.PixelSpacingRow ?? 1.0;
                double thickness = slice.SliceThickness > 0 ? slice.SliceThickness : 1.0;
                return (
                    (float)(column * columnSpacing),
                    _fallbackDepth * (float)(thickness * Math.Max(1, slice.Rows)),
                    (float)(-row * rowSpacing));
            }

            // PixelSpacing is (between rows, between columns): the row index steps along the
            // column axis, and the column index along the row axis.
            double alongRow = column * (slice.PixelSpacingColumn ?? 1.0);
            double alongColumn = row * (slice.PixelSpacingRow ?? 1.0);

            double left = _origin[0] + (alongRow * _rowAxis[0]) + (alongColumn * _columnAxis[0]);
            double posterior = _origin[1] + (alongRow * _rowAxis[1]) + (alongColumn * _columnAxis[1]);
            double superior = _origin[2] + (alongRow * _rowAxis[2]) + (alongColumn * _columnAxis[2]);

            return ((float)left, (float)superior, (float)-posterior);
        }
    }

    // Centre on the bounding box and divide by its longest side, so the camera's fixed distance
    // frames any series. One divisor for all three axes keeps the aspect ratio.
    private static VolumeTransform FitInUnitCube(List<float> positions)
    {
        if (positions.Count == 0)
        {
            return VolumeTransform.Identity;
        }

        Span<float> minimum = [float.MaxValue, float.MaxValue, float.MaxValue];
        Span<float> maximum = [float.MinValue, float.MinValue, float.MinValue];

        for (int i = 0; i < positions.Count; i++)
        {
            int axis = i % 3;
            minimum[axis] = Math.Min(minimum[axis], positions[i]);
            maximum[axis] = Math.Max(maximum[axis], positions[i]);
        }

        Span<float> centre =
        [
            (minimum[0] + maximum[0]) / 2f,
            (minimum[1] + maximum[1]) / 2f,
            (minimum[2] + maximum[2]) / 2f,
        ];

        float longestSide = Math.Max(
            maximum[0] - minimum[0],
            Math.Max(maximum[1] - minimum[1], maximum[2] - minimum[2]));
        float divisor = longestSide > 0f ? longestSide : 1f;

        for (int i = 0; i < positions.Count; i++)
        {
            positions[i] = (positions[i] - centre[i % 3]) / divisor;
        }

        return new VolumeTransform(new Vector3(centre[0], centre[1], centre[2]), divisor);
    }

    private static void ApplyTransform(List<float> positions, VolumeTransform transform)
    {
        for (int i = 0; i < positions.Count; i += 3)
        {
            var point = transform.Normalize(new Vector3(positions[i], positions[i + 1], positions[i + 2]));
            positions[i] = point.X;
            positions[i + 1] = point.Y;
            positions[i + 2] = point.Z;
        }
    }
}
