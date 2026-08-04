using DeepBridge.DicomCore.Imaging;
using DeepBridge.DicomCore.Models;

namespace DeepBridge.DicomCore.Volume;

// Reconstruction volumique a partir d'une serie de coupes DICOM fenetrees : un point par
// pixel dont l'intensite depasse le seuil. Volonte du decoupage (cf. DEEPBRIDGE_ARCHITECTURE_V2.md,
// D1/principe "une responsabilite, un module") : cette classe ne connait ni GL ni System.Drawing,
// donc testable sans contexte graphique. Le rendu (VBO, shaders, camera) vit dans apps/desktop.
public static class VolumePointCloudBuilder
{
    public static VolumePointCloud Build(
        DicomMetadata[] slices,
        int minSlice,
        int maxSlice,
        byte intensityThreshold = 40,
        int pixelStride = 2,
        int windowWidth = -1,
        int windowCenter = -1)
    {
        if (slices.Length == 0)
        {
            throw new ArgumentException("slices ne doit pas etre vide.", nameof(slices));
        }

        minSlice = Math.Clamp(minSlice, 0, slices.Length - 1);
        maxSlice = Math.Clamp(maxSlice, minSlice, slices.Length - 1);
        pixelStride = Math.Max(1, pixelStride);

        var first = slices[minSlice];
        double pixelSpacing = first.PixelSpacing > 0 ? first.PixelSpacing : 1.0;
        double sliceThickness = first.SliceThickness > 0 ? first.SliceThickness : 1.0;

        double physicalWidth = first.Columns * pixelSpacing;
        double physicalHeight = first.Rows * pixelSpacing;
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
