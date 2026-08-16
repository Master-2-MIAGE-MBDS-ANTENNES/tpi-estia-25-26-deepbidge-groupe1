namespace DeepBridge.Dicom.Imaging;

/// <summary>Outline of a binary mask: the mask pixels that touch the outside. An outline and
/// not a fill, so the wall whose thickness is being judged stays visible.</summary>
public static class MaskOutline
{
    /// <param name="inMask">Binary mask, row by row, of length <c>width * height</c>.</param>
    public static bool[] Extract(bool[] inMask, int width, int height)
    {
        if (inMask.Length != width * height)
        {
            throw new ArgumentException($"inMask must hold {width * height} pixels.", nameof(inMask));
        }

        var outline = new bool[inMask.Length];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int index = (y * width) + x;
                outline[index] = inMask[index] && TouchesOutside(inMask, width, height, x, y);
            }
        }

        return outline;
    }

    // The image edge counts as outside, so a mask running into it still draws a closed contour.
    private static bool TouchesOutside(bool[] inMask, int width, int height, int x, int y) =>
        x == 0 || y == 0 || x == width - 1 || y == height - 1
        || !inMask[(y * width) + x - 1]
        || !inMask[(y * width) + x + 1]
        || !inMask[((y - 1) * width) + x]
        || !inMask[((y + 1) * width) + x];
}
