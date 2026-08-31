using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using DeepBridge.Dicom.Imaging;
using DeepBridge.Dicom.Models;
using DeepBridge.Dicom.Volume;

namespace DeepBridge.Desktop.Infrastructure.Rendering;

public enum SlicePalette
{
    Grayscale,
    Inverted,
    HotIron,
}

// Turns a windowed DICOM slice into an Avalonia Bitmap, keeping Avalonia out of DeepBridge.Dicom.
public class AvaloniaBitmapConverter
{
    public static Bitmap ConvertToAvaloniaBitmap(
        DicomMetadata metadata,
        int? windowWidth = null,
        int? windowCenter = null,
        SlicePalette palette = SlicePalette.Grayscale)
    {
        var grayscale = DicomWindowRenderer.ConvertToGrayscaleBytes(metadata, windowWidth, windowCenter);
        return ToBitmap(grayscale, metadata.Columns, metadata.Rows, palette);
    }

    private static Bitmap ToBitmap(
        byte[] grayscale, int width, int height, SlicePalette palette = SlicePalette.Grayscale)
    {
        var rgba = new byte[grayscale.Length * 4];
        for (int i = 0, j = 0; i < grayscale.Length; i++, j += 4)
        {
            byte v = grayscale[i];
            (byte red, byte green, byte blue) = palette switch
            {
                SlicePalette.Inverted => ((byte)(255 - v), (byte)(255 - v), (byte)(255 - v)),
                SlicePalette.HotIron => (
                    (byte)Math.Min(255, v * 3),
                    (byte)Math.Clamp((v * 3) - 255, 0, 255),
                    (byte)Math.Clamp((v * 3) - 510, 0, 255)),
                _ => (v, v, v),
            };
            rgba[j] = blue;
            rgba[j + 1] = green;
            rgba[j + 2] = red;
            rgba[j + 3] = 255;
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

    /// <summary>The model's working resolution, which is what the request's pixel_spacing_mm
    /// must describe.</summary>
    public const int ApiInputWidth = 256;
    public const int ApiInputHeight = 256;

    // Downscaled to the resolution the service works at: it resizes every slice to 256x256
    // before inference anyway. Resampled on the grayscale bytes rather than through
    // Bitmap.CreateScaledBitmap, which Skia rejects for a WriteableBitmap source.
    public static byte[] EncodePng(DicomMetadata metadata, int? windowWidth = null, int? windowCenter = null)
    {
        var grayscale = DicomWindowRenderer.ConvertToGrayscaleBytes(metadata, windowWidth, windowCenter);
        var scaled = DicomWindowRenderer.Resample(
            grayscale, metadata.Columns, metadata.Rows, ApiInputWidth, ApiInputHeight);

        using var stream = new MemoryStream();
        using var bitmap = ToBitmap(scaled, ApiInputWidth, ApiInputHeight);
        bitmap.Save(stream, new PngBitmapEncoderOptions());
        return stream.ToArray();
    }

    public static Bitmap DecodePng(byte[] png)
    {
        using var stream = new MemoryStream(png);
        return new Bitmap(stream);
    }

    private const byte MaskThreshold = 128;

    public static VolumeMask DecodeVolumeMask(byte[] png, int sliceIndex)
    {
        using var stream = new MemoryStream(png);
        using var decoded = WriteableBitmap.Decode(stream);
        int width = decoded.PixelSize.Width;
        int height = decoded.PixelSize.Height;
        var pixels = new bool[width * height];
        using (var frame = decoded.Lock())
        {
            ReadMask(frame, pixels, width, height);
        }

        return new VolumeMask(sliceIndex, width, height, pixels);
    }


    /// <summary>The segmentation mask as an opaque red outline. An outline and not a fill: a
    /// fill hides the wall whose thickness the practitioner is judging.</summary>
    public static Bitmap DecodeMaskAsRedOutline(byte[] png)
    {
        using var stream = new MemoryStream(png);

        // WriteableBitmap and not Bitmap: Bitmap.CopyPixels throws "not supported for this
        // bitmap type" on what Skia decodes from a stream.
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

    // The decoder picks its format; a grayscale mask carries the same value in every channel,
    // so the step is derived from the stride rather than from an assumed format.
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
