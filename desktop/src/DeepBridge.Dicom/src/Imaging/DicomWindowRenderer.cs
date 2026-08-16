using System.Runtime.InteropServices;
using DeepBridge.Dicom.Models;

namespace DeepBridge.Dicom.Imaging;

// Applies windowing (width/center) to raw DICOM pixels, producing 8-bit grayscale.
public class DicomWindowRenderer
{
    /// <param name="windowWidth">`null` to use the value carried by the slice itself.</param>
    /// <param name="windowCenter">`null` to use the slice's own. Never a sentinel: -1 HU is a
    /// legitimate centre, and lung presets sit at -600.</param>
    public static byte[] ConvertToGrayscaleBytes(
        DicomMetadata metadata, int? windowWidth = null, int? windowCenter = null)
    {
        int width = Math.Max(1, windowWidth ?? metadata.WindowWidth);
        int center = windowCenter ?? metadata.WindowCenter;

        // AsSpan and not ToArray: this runs per displayed slice and for every slice of the
        // neck search, and each copy is half a megabyte.
        var pixelDataArray = CollectionsMarshal.AsSpan(metadata.PixelData);
        var mask = (ushort)(ushort.MaxValue >> (metadata.BitsAllocated - metadata.BitsStored));
        var maxValue = Math.Pow(2, metadata.BitsStored);
        var windowHalf = ((width - 1) / 2.0) - 0.5;

        int pixelCount = metadata.Rows * metadata.Columns;
        var output = new byte[pixelCount];

        for (int i = 0, j = 0; i < pixelCount; i++, j += 2)
        {
            ushort pixelValue = (ushort)(pixelDataArray[j] | (pixelDataArray[j + 1] << 8));
            double hounsfield = pixelValue & mask;

            if (metadata.PixelRepresentation == 1 && hounsfield > (maxValue / 2))
            {
                hounsfield -= maxValue;
            }

            hounsfield = metadata.RescaleSlope * hounsfield + metadata.RescaleIntercept;

            byte intensity;
            if (hounsfield <= center - windowHalf)
            {
                intensity = 0;
            }
            else if (hounsfield >= center + windowHalf)
            {
                intensity = 255;
            }
            else
            {
                intensity = (byte)(((hounsfield - (center - 0.5)) / (width - 1) + 0.5) * 255);
            }

            output[i] = intensity;
        }

        return output;
    }

    /// <summary>Box-average resample of an 8-bit grayscale buffer.</summary>
    /// <remarks>
    /// Averaging rather than dropping pixels: a carotid lumen is a handful of pixels across, and
    /// nearest-neighbour on a 2:1 reduction can drop it entirely between two sampled rows.
    /// </remarks>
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
