using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using DeepBridge.Dicom.Imaging;
using DeepBridge.Dicom.Models;
using DeepBridge.Dicom.Volume;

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

    /// <summary>
    /// Une reconstruction multi-plan (#52) en bitmap. Ses pixels ne sont pas carrés — l'écart
    /// entre coupes n'est pas le pas de la grille dans le plan — et c'est le DPI du bitmap qui
    /// porte ce rapport : `Stretch="Uniform"` étire alors l'image aux bonnes proportions, sans
    /// rééchantillonner quoi que ce soit. Avalonia calcule `Size = pixels × 96 / dpi`, donc un
    /// DPI de `96 / mm` donne une taille en millimètres.
    /// </summary>
    public static Bitmap FromReslice(Reslice reslice) =>
        ToBitmap(
            reslice.Grayscale,
            reslice.Width,
            reslice.Height,
            new Vector(96 / reslice.PixelWidthMm, 96 / reslice.PixelHeightMm));

    private static Bitmap ToBitmap(byte[] grayscale, int width, int height, Vector? dpi = null)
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
            dpi ?? new Vector(96, 96),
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

    /// <summary>Seuil de binarisation du masque : il revient en 0/255, tout milieu est du bruit d'encodage.</summary>
    private const byte MaskThreshold = 128;

    /// <summary>
    /// Le masque de segmentation en contour rouge opaque, le reste transparent.
    /// Contour et non aplat : un aplat, même translucide, masque la paroi dont le
    /// praticien juge l'épaisseur — c'est précisément ce qu'il regarde (#36).
    /// </summary>
    public static Bitmap DecodeMaskAsRedOutline(byte[] png)
    {
        using var stream = new MemoryStream(png);

        // Décodé en WriteableBitmap et non en Bitmap : `Bitmap.CopyPixels` lève
        // « not supported for this bitmap type » sur ce que Skia rend depuis un flux.
        // Un WriteableBitmap, lui, se verrouille et se lit.
        using var decoded = WriteableBitmap.Decode(stream);
        int width = decoded.PixelSize.Width;
        int height = decoded.PixelSize.Height;

        var inMask = new bool[width * height];
        using (var frame = decoded.Lock())
        {
            ReadMask(frame, inMask, width, height);
        }

        return Paint(MaskOutline.Extract(inMask, width, height), width, height);
    }

    // Le décodeur choisit son format ; seule la disposition des canaux change, et un masque
    // en niveaux de gris porte la même valeur dans chacun. Le pas se déduit de la foulée
    // plutôt que d'un format supposé.
    private static unsafe void ReadMask(ILockedFramebuffer frame, bool[] inMask, int width, int height)
    {
        int bytesPerPixel = frame.RowBytes / width;
        var row = (byte*)frame.Address;
        for (int y = 0; y < height; y++, row += frame.RowBytes)
        {
            for (int x = 0; x < width; x++)
            {
                inMask[(y * width) + x] = row[x * bytesPerPixel] >= MaskThreshold;
            }
        }
    }

    // Opaque red where the contour runs, fully transparent everywhere else.
    private static Bitmap Paint(bool[] outline, int width, int height)
    {
        var rgba = new byte[width * height * 4];
        for (int i = 0; i < outline.Length; i++)
        {
            if (!outline[i])
            {
                continue;
            }

            int offset = i * 4;
            rgba[offset] = 0;         // B
            rgba[offset + 1] = 0;     // G
            rgba[offset + 2] = 255;   // R
            rgba[offset + 3] = 255;   // A
        }

        var bitmap = new WriteableBitmap(
            new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);

        using (var buffer = bitmap.Lock())
        {
            Marshal.Copy(rgba, 0, buffer.Address, rgba.Length);
        }

        return bitmap;
    }
}
