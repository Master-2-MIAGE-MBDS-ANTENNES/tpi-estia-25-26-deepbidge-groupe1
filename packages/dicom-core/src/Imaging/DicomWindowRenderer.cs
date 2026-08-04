using DeepBridge.DicomCore.Models;

namespace DeepBridge.DicomCore.Imaging;

// Applique le fenetrage (window width/center) sur les pixels bruts d'une coupe DICOM
// pour produire une image en niveaux de gris (0-255).
public class DicomWindowRenderer
{
    public static byte[] ConvertToGrayscaleBytes(DicomMetadata metadata, int windowWidth = -1, int windowCenter = -1)
    {
        if (windowWidth == -1)
        {
            windowWidth = metadata.WindowWidth;
        }

        if (windowCenter == -1)
        {
            windowCenter = metadata.WindowCenter;
        }

        var pixelDataArray = metadata.PixelData.ToArray();
        var mask = (ushort)(ushort.MaxValue >> (metadata.BitsAllocated - metadata.BitsStored));
        var maxValue = Math.Pow(2, metadata.BitsStored);
        var windowHalf = ((windowWidth - 1) / 2.0) - 0.5;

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
            if (hounsfield <= windowCenter - windowHalf)
            {
                intensity = 0;
            }
            else if (hounsfield >= windowCenter + windowHalf)
            {
                intensity = 255;
            }
            else
            {
                intensity = (byte)(((hounsfield - (windowCenter - 0.5)) / (windowWidth - 1) + 0.5) * 255);
            }

            output[i] = intensity;
        }

        return output;
    }

}
