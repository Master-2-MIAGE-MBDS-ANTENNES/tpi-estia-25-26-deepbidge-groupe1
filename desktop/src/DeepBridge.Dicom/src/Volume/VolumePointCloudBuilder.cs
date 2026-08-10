using DeepBridge.Dicom.Imaging;
using DeepBridge.Dicom.Models;

namespace DeepBridge.Dicom.Volume;

// One point per pixel above the threshold, from windowed DICOM slices.
// Knows nothing about GL: testable headless. Rendering lives in DeepBridge.Desktop.
//
// Voxels are placed from the geometry the slices carry, not from their index in the array.
// Nothing here assumes an acquisition plane: axial, sagittal, coronal and oblique series all
// land the same way up, because each pixel's position comes from the patient coordinate
// system rather than from a convention about what "the slice axis" means.
public static class VolumePointCloudBuilder
{
    /// <summary>Upper bound on sampled pixels, before the intensity threshold cuts it further.</summary>
    private const long MaxPoints = 4_000_000;

    public static VolumePointCloud Build(
        DicomMetadata[] slices,
        int minSlice,
        int maxSlice,
        byte intensityThreshold = 40,
        int pixelStride = 2,
        int? windowWidth = null,
        int? windowCenter = null)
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

        // ponytail: widen the stride until the cloud fits the budget, instead of decimating
        // afterwards. A full 572-slice series at stride 2 is ~37M points -- minutes and GBs.
        // Raise MaxPoints (or add a real decimation pass) if the preview looks too sparse.
        long candidates = (long)sliceCount * first.Rows * first.Columns;
        while (candidates / ((long)pixelStride * pixelStride) > MaxPoints)
        {
            pixelStride++;
        }

        var positions = new List<float>();
        var intensities = new List<float>();

        for (int index = minSlice; index <= maxSlice; index++)
        {
            var slice = slices[index];
            var grayscale = DicomWindowRenderer.ConvertToGrayscaleBytes(slice, windowWidth, windowCenter);
            var geometry = SliceGeometry.For(slice, index - minSlice, sliceCount);

            for (int row = 0; row < slice.Rows; row += pixelStride)
            {
                int rowOffset = row * slice.Columns;
                for (int column = 0; column < slice.Columns; column += pixelStride)
                {
                    byte intensity = grayscale[rowOffset + column];
                    if (intensity < intensityThreshold)
                    {
                        continue;
                    }

                    var (x, y, z) = geometry.Locate(slice, row, column);
                    positions.Add(x);
                    positions.Add(y);
                    positions.Add(z);
                    intensities.Add(intensity / 255f);
                }
            }
        }

        FitInUnitCube(positions);
        return new VolumePointCloud(positions.ToArray(), intensities.ToArray());
    }

    /// <summary>
    /// Places the pixels of one slice in render space: X to the patient's left, Y towards the
    /// head, Z towards the viewer.
    /// </summary>
    /// <remarks>
    /// DICOM patient space is LPS -- +X left, +Y posterior, +Z superior -- and it is defined
    /// against the patient, not against the acquisition. Reading it is what makes any slice
    /// orientation work: the head ends up up because +Z means "towards the head", not because
    /// the slices happened to be stacked head to feet.
    ///
    /// Y and Z are swapped to put the head up, and one of them is negated: swapping two axes
    /// on its own mirrors the volume, and left/right is not a cosmetic detail when the whole
    /// point is to tell one carotid from the other.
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
            // Without both tags the slice carries no 3D geometry. Rather than invent one, fall
            // back to stacking by index -- correct for a transverse series, which is what every
            // series in the dataset is, and honestly wrong for anything else.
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
                // Index-based fallback, in the same render axes as the real thing.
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
    // frames any series. Aspect ratios survive: one divisor for all three axes.
    private static void FitInUnitCube(List<float> positions)
    {
        if (positions.Count == 0)
        {
            return;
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
    }
}
