using DeepBridge.Dicom.Imaging;

namespace DeepBridge.Dicom.Tests;

public class MaskOutlineTests
{
    [Fact]
    public void Extract_KeepsTheBorderAndHollowsTheInside()
    {
        // Carré plein 3x3 au centre d'une image 5x5 : son seul pixel intérieur est le centre.
        var mask = Square(5, 5, left: 1, top: 1, size: 3);

        var outline = MaskOutline.Extract(mask, 5, 5);

        Assert.False(outline[(2 * 5) + 2]);
        Assert.Equal(8, outline.Count(pixel => pixel));
    }

    [Fact]
    public void Extract_DrawsNothingOutsideTheMask()
    {
        var mask = Square(5, 5, left: 1, top: 1, size: 3);

        var outline = MaskOutline.Extract(mask, 5, 5);

        for (int i = 0; i < mask.Length; i++)
        {
            Assert.False(outline[i] && !mask[i]);
        }
    }

    [Fact]
    public void Extract_OnAMaskTouchingTheEdge_StaysClosed()
    {
        // Le bord de l'image compte comme extérieur : sans ça le contour serait ouvert
        // sur une carotide coupée par le cadre.
        var mask = Square(3, 3, left: 0, top: 0, size: 3);

        var outline = MaskOutline.Extract(mask, 3, 3);

        Assert.False(outline[(1 * 3) + 1]);
        Assert.Equal(8, outline.Count(pixel => pixel));
    }

    [Fact]
    public void Extract_OnAnEmptyMask_DrawsNothing()
    {
        var outline = MaskOutline.Extract(new bool[4 * 4], 4, 4);

        Assert.DoesNotContain(true, outline);
    }

    [Fact]
    public void Extract_OnMismatchedDimensions_Throws()
    {
        Assert.Throws<ArgumentException>(() => MaskOutline.Extract(new bool[5], 3, 3));
    }

    private static bool[] Square(int width, int height, int left, int top, int size)
    {
        var mask = new bool[width * height];
        for (int y = top; y < top + size; y++)
        {
            for (int x = left; x < left + size; x++)
            {
                mask[(y * width) + x] = true;
            }
        }
        return mask;
    }
}
