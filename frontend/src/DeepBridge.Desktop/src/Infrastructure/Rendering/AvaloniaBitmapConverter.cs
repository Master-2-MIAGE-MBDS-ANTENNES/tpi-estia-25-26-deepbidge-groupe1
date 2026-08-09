using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using DeepBridge.Dicom.Domain.Imaging;
using DeepBridge.Dicom.Domain.Models;

namespace DeepBridge.Desktop.Infrastructure.Rendering;

// Turns a windowed DICOM slice into an Avalonia Bitmap.
// Keeps the Avalonia dependency out of dicom-core, which stays UI-free.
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

    // PNG encoding for the ai-api payload: Avalonia writes PNG, so dicom-core keeps
    // needing no image codec of its own.
    public static byte[] EncodePng(DicomMetadata metadata, int windowWidth = -1, int windowCenter = -1)
    {
        using var stream = new MemoryStream();
        ConvertToAvaloniaBitmap(metadata, windowWidth, windowCenter).Save(stream);
        return stream.ToArray();
    }

    // Segmentation masks come back as PNG: decoded here to be overlaid on the slice.
    public static Bitmap DecodePng(byte[] png)
    {
        using var stream = new MemoryStream(png);
        return new Bitmap(stream);
    }
}
