using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using DeepBridge.Dicom.Imaging;
using DeepBridge.Dicom.Models;

namespace DeepBridge.Desktop.Infrastructure.Rendering;

// Turns a windowed DICOM slice into an Avalonia Bitmap.
// Keeps the Avalonia dependency out of dicom-core, which stays UI-free.
public class AvaloniaBitmapConverter
{
    public static Bitmap ConvertToAvaloniaBitmap(DicomMetadata metadata, int? windowWidth = null, int? windowCenter = null)
    {
        var grayscale = DicomWindowRenderer.ConvertToGrayscaleBytes(metadata, windowWidth, windowCenter);
        return ToBitmap(grayscale, metadata.Columns, metadata.Rows);
    }

    private static Bitmap ToBitmap(byte[] grayscale, int width, int height)
    {
        var rgba = new byte[grayscale.Length * 4];
        for (int i = 0, j = 0; i < grayscale.Length; i++, j += 4)
        {
            byte v = grayscale[i];
            rgba[j] = v;       // B
            rgba[j + 1] = v;   // G
            rgba[j + 2] = v;   // R
            rgba[j + 3] = 255; // A
        }

        var bmp = new WriteableBitmap(
            new PixelSize(width, height),
            new Vector(96, 96),
            PixelFormat.Rgb32,
            AlphaFormat.Opaque
        );

        using (var fb = bmp.Lock())
        {
            Marshal.Copy(rgba, 0, fb.Address, rgba.Length);
        }

        return bmp;
    }

    /// <summary>Résolution de travail du modèle (`AI_API_IMG_WIDTH`/`_HEIGHT`), donc celle des
    /// coupes envoyées : c'est elle que doit décrire le `pixel_spacing_mm` de la requête.</summary>
    public const int ApiInputWidth = 256;
    public const int ApiInputHeight = 256;

    // PNG encoding for the ai-api payload: Avalonia writes PNG, so dicom-core keeps
    // needing no image codec of its own.
    //
    // Downscaled to the resolution the service works at: it resizes every slice to 256x256
    // before inference anyway, so a 512x512 payload is four times the bytes for pixels that
    // get thrown away. Same measurements, quarter of the upload.
    //
    // Resampled on the grayscale bytes rather than through Bitmap.CreateScaledBitmap: Skia
    // rejects a WriteableBitmap as a resize source ("Invalid source bitmap type"), and this
    // way the full-resolution bitmap is never allocated at all.
    public static byte[] EncodePng(DicomMetadata metadata, int? windowWidth = null, int? windowCenter = null)
    {
        var grayscale = DicomWindowRenderer.ConvertToGrayscaleBytes(metadata, windowWidth, windowCenter);
        var scaled = DicomWindowRenderer.Resample(
            grayscale, metadata.Columns, metadata.Rows, ApiInputWidth, ApiInputHeight);

        using var stream = new MemoryStream();
        using var bitmap = ToBitmap(scaled, ApiInputWidth, ApiInputHeight);
        bitmap.Save(stream);
        return stream.ToArray();
    }

    // Segmentation masks come back as PNG: decoded here to be overlaid on the slice.
    public static Bitmap DecodePng(byte[] png)
    {
        using var stream = new MemoryStream(png);
        return new Bitmap(stream);
    }
}
