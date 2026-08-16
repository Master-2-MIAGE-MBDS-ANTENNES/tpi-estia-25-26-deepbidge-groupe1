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
        var windowing = Windowing.For(metadata, windowWidth, windowCenter);
        var pixelData = CollectionsMarshal.AsSpan(metadata.PixelData);

        int pixelCount = metadata.Rows * metadata.Columns;
        var output = new byte[pixelCount];

        for (int i = 0; i < pixelCount; i++)
        {
            output[i] = windowing.Map(pixelData, i);
        }

        return output;
    }

    /// <summary>Le fenêtrage d'une coupe, préparé une fois puis appliqué pixel par pixel.</summary>
    /// <remarks>
    /// Extrait pour la reconstruction multi-plan (#52) : elle ne lit qu'une ligne ou une colonne
    /// par coupe, et convertir la coupe entière pour en garder 512 pixels coûtait 512 fois trop.
    /// Le calcul est celui de `ConvertToGrayscaleBytes`, qui passe désormais par ici : une seule
    /// implémentation du fenêtrage, pas deux qui divergeront.
    /// </remarks>
    public readonly struct Windowing
    {
        private readonly ushort _mask;
        private readonly double _maxValue;
        private readonly bool _signed;
        private readonly double _slope;
        private readonly double _intercept;
        private readonly double _center;
        private readonly double _width;
        private readonly double _half;

        private Windowing(
            ushort mask, double maxValue, bool signed,
            double slope, double intercept, double center, double width)
        {
            _mask = mask;
            _maxValue = maxValue;
            _signed = signed;
            _slope = slope;
            _intercept = intercept;
            _center = center;
            _width = width;
            _half = ((width - 1) / 2.0) - 0.5;
        }

        public static Windowing For(
            DicomMetadata metadata, int? windowWidth = null, int? windowCenter = null) =>
            new(
                mask: (ushort)(ushort.MaxValue >> (metadata.BitsAllocated - metadata.BitsStored)),
                maxValue: Math.Pow(2, metadata.BitsStored),
                signed: metadata.PixelRepresentation == 1,
                slope: metadata.RescaleSlope,
                intercept: metadata.RescaleIntercept,
                center: windowCenter ?? metadata.WindowCenter,
                width: Math.Max(1, windowWidth ?? metadata.WindowWidth));

        /// <summary>L'intensité 8 bits du pixel d'indice `pixelIndex`, deux octets par pixel.</summary>
        public byte Map(ReadOnlySpan<byte> pixelData, int pixelIndex)
        {
            int offset = pixelIndex * 2;
            ushort pixelValue = (ushort)(pixelData[offset] | (pixelData[offset + 1] << 8));
            double hounsfield = pixelValue & _mask;

            if (_signed && hounsfield > (_maxValue / 2))
            {
                hounsfield -= _maxValue;
            }

            hounsfield = (_slope * hounsfield) + _intercept;

            if (hounsfield <= _center - _half)
            {
                return 0;
            }

            if (hounsfield >= _center + _half)
            {
                return 255;
            }

            return (byte)(((hounsfield - (_center - 0.5)) / (_width - 1) + 0.5) * 255);
        }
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
