using DeepBridge.Dicom.Imaging;
using DeepBridge.Dicom.Models;

namespace DeepBridge.Dicom.Volume;

// One point per pixel above the threshold, from windowed DICOM slices.
// Knows nothing about GL: testable headless. Rendering lives in DeepBridge.Desktop.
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

        // ponytail: widen the stride until the cloud fits the budget, instead of decimating
        // afterwards. A full 572-slice series at stride 2 is ~37M points -- minutes and GBs.
        // Raise MaxPoints (or add a real decimation pass) if the preview looks too sparse.
        long candidates = (long)(maxSlice - minSlice + 1) * first.Rows * first.Columns;
        while (candidates / ((long)pixelStride * pixelStride) > MaxPoints)
        {
            pixelStride++;
        }
        // ponytail: isotropic fallback when spacing is missing — fine for a preview whose
        // output is normalized anyway. O2's pixel -> mm math must refuse null instead.
        double rowSpacing = first.PixelSpacingRow ?? 1.0;
        double columnSpacing = first.PixelSpacingColumn ?? 1.0;
        double sliceThickness = first.SliceThickness > 0 ? first.SliceThickness : 1.0;

        double physicalWidth = first.Columns * columnSpacing;
        double physicalHeight = first.Rows * rowSpacing;
        int sliceCount = maxSlice - minSlice + 1;
        double physicalDepth = sliceCount * sliceThickness;

        double maxDimension = Math.Max(physicalWidth, Math.Max(physicalHeight, physicalDepth));
        if (maxDimension <= 0)
        {
            maxDimension = 1.0;
        }

        float scaleX = (float)(physicalWidth / maxDimension);
        float scaleY = (float)(physicalHeight / maxDimension);
        float scaleZ = (float)(physicalDepth / maxDimension);

        var positions = new List<float>();
        var intensities = new List<float>();

        for (int z = minSlice; z <= maxSlice; z++)
        {
            var slice = slices[z];
            var grayscale = DicomWindowRenderer.ConvertToGrayscaleBytes(slice, windowWidth, windowCenter);
            float normalizedZ = sliceCount > 1 ? ((float)(z - minSlice) / (sliceCount - 1)) - 0.5f : 0f;

            int columnDivisor = Math.Max(1, slice.Columns - 1);
            int rowDivisor = Math.Max(1, slice.Rows - 1);

            for (int y = 0; y < slice.Rows; y += pixelStride)
            {
                int rowOffset = y * slice.Columns;
                for (int x = 0; x < slice.Columns; x += pixelStride)
                {
                    byte intensity = grayscale[rowOffset + x];
                    if (intensity < intensityThreshold)
                    {
                        continue;
                    }

                    float normalizedX = ((float)x / columnDivisor) - 0.5f;
                    float normalizedY = ((float)y / rowDivisor) - 0.5f;

                    positions.Add(normalizedX * scaleX);
                    positions.Add(normalizedY * scaleY);
                    positions.Add(normalizedZ * scaleZ);
                    intensities.Add(intensity / 255f);
                }
            }
        }

        return new VolumePointCloud(positions.ToArray(), intensities.ToArray());
    }
}
