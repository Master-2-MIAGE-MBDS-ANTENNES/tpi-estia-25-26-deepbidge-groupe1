using System.Runtime.InteropServices;
using DeepBridge.Dicom.Models;

namespace DeepBridge.Dicom.Imaging;

public class DicomWindowRenderer
{
    public static float[] ConvertToHounsfieldValues(DicomMetadata metadata)
    {
        var pixelData = CollectionsMarshal.AsSpan(metadata.PixelData);
        int pixelCount = metadata.Rows * metadata.Columns;
        if (metadata.BitsAllocated != 16 || metadata.BitsStored is <= 0 or > 16
            || pixelData.Length < pixelCount * 2)
        {
            throw new ArgumentException("Only complete 16-bit DICOM pixel buffers are supported.", nameof(metadata));
        }

        var mask = (ushort)(ushort.MaxValue >> (metadata.BitsAllocated - metadata.BitsStored));
        double signedLimit = Math.Pow(2, metadata.BitsStored - 1);
        double signedRange = Math.Pow(2, metadata.BitsStored);
        var output = new float[pixelCount];

        for (int i = 0, j = 0; i < pixelCount; i++, j += 2)
        {
            double stored = (ushort)(pixelData[j] | (pixelData[j + 1] << 8)) & mask;
            if (metadata.PixelRepresentation == 1 && stored >= signedLimit)
            {
                stored -= signedRange;
            }

            output[i] = (float)((metadata.RescaleSlope * stored) + metadata.RescaleIntercept);
        }

        return output;
    }

    public static byte[] ConvertToGrayscaleBytes(
        DicomMetadata metadata, int? windowWidth = null, int? windowCenter = null)
    {
        int width = Math.Max(1, windowWidth ?? metadata.WindowWidth);
        int center = windowCenter ?? metadata.WindowCenter;
        return WindowHounsfieldValues(ConvertToHounsfieldValues(metadata), width, center);
    }

    public static byte[] WindowHounsfieldValues(float[] hounsfieldValues, int windowWidth, int windowCenter)
    {
        int width = Math.Max(1, windowWidth);
        var windowHalf = ((width - 1) / 2.0) - 0.5;
        var output = new byte[hounsfieldValues.Length];

        for (int i = 0; i < output.Length; i++)
        {
            double hounsfield = hounsfieldValues[i];
            if (hounsfield <= windowCenter - windowHalf)
            {
                output[i] = 0;
            }
            else if (hounsfield >= windowCenter + windowHalf)
            {
                output[i] = 255;
            }
            else
            {
                output[i] = (byte)(((hounsfield - (windowCenter - 0.5)) / (width - 1) + 0.5) * 255);
            }
        }

        return output;
    }

    public static byte[] Resample(
        byte[] source, int sourceWidth, int sourceHeight, int targetWidth, int targetHeight)
    {
        if (sourceWidth <= 0 || sourceHeight <= 0 || targetWidth <= 0 || targetHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(targetWidth), "Dimensions must be positive.");
        }

        var output = new byte[targetWidth * targetHeight];
        for (int y = 0; y < targetHeight; y++)
        {
            int firstRow = y * sourceHeight / targetHeight;
            int lastRow = Math.Max(firstRow + 1, (y + 1) * sourceHeight / targetHeight);
            for (int x = 0; x < targetWidth; x++)
            {
                int firstColumn = x * sourceWidth / targetWidth;
                int lastColumn = Math.Max(firstColumn + 1, (x + 1) * sourceWidth / targetWidth);
                int sum = 0;
                int count = 0;
                for (int sourceRow = firstRow; sourceRow < lastRow; sourceRow++)
                {
                    int rowOffset = sourceRow * sourceWidth;
                    for (int sourceColumn = firstColumn; sourceColumn < lastColumn; sourceColumn++)
                    {
                        sum += source[rowOffset + sourceColumn];
                        count++;
                    }
                }
                output[(y * targetWidth) + x] = (byte)(sum / count);
            }
        }
        return output;
    }
}
