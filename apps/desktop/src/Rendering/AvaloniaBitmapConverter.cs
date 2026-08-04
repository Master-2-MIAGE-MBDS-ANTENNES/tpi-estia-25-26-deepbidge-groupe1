using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using DeepBridge.DicomCore.Imaging;
using DeepBridge.DicomCore.Models;

namespace DeepBridge.Desktop.Rendering;

// Convertit une coupe DICOM fenetree (DicomWindowRenderer) en Bitmap Avalonia affichable.
// Isole la dependance a Avalonia hors de dicom-core (qui reste zero-UI).
public class AvaloniaBitmapConverter
{
    public static Bitmap ConvertToAvaloniaBitmap(DicomMetadata metadata, int windowWidth = -1, int windowCenter = -1)
    {
        var grayscale = DicomWindowRenderer.ConvertToGrayscaleBytes(metadata, windowWidth, windowCenter);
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
            new PixelSize(metadata.Columns, metadata.Rows),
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

}
