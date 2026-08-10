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

        var pixelDataArray = metadata.PixelData.ToArray();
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

}
