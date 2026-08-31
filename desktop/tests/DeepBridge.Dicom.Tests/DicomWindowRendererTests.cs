using DeepBridge.Dicom.Imaging;
using DeepBridge.Dicom.Models;

namespace DeepBridge.Dicom.Tests;

public class DicomWindowRendererTests
{
    private static DicomMetadata CreateSinglePixelDicom(ushort rawPixelValue, double rescaleSlope = 1, double rescaleIntercept = 0)
    {
        return new DicomMetadata
        {
            Rows = 1,
            Columns = 1,
            BitsAllocated = 16,
            BitsStored = 16,
            PixelRepresentation = 0,
            RescaleSlope = rescaleSlope,
            RescaleIntercept = rescaleIntercept,
            PixelData = [(byte)(rawPixelValue & 0xFF), (byte)((rawPixelValue >> 8) & 0xFF)],
        };
    }

    [Fact]
    public void ConvertToGrayscaleBytes_ClampsBelowWindow_ToZero()
    {
        // hounsfield = -1024 (air); window 40/400 has its lower bound at -159
        var metadata = CreateSinglePixelDicom(rawPixelValue: 0, rescaleIntercept: -1024);

        var result = DicomWindowRenderer.ConvertToGrayscaleBytes(metadata, windowWidth: 400, windowCenter: 40);

        Assert.Equal(0, result[0]);
    }

    [Fact]
    public void ConvertToGrayscaleBytes_ClampsAboveWindow_To255()
    {
        // hounsfield = 276, above the upper bound (239) of window 40/400
        var metadata = CreateSinglePixelDicom(rawPixelValue: 1300, rescaleIntercept: -1024);

        var result = DicomWindowRenderer.ConvertToGrayscaleBytes(metadata, windowWidth: 400, windowCenter: 40);

        Assert.Equal(255, result[0]);
    }

    [Fact]
    public void ConvertToGrayscaleBytes_AtWindowCenter_IsMidGray()
    {
        var metadata = CreateSinglePixelDicom(rawPixelValue: 40);

        var result = DicomWindowRenderer.ConvertToGrayscaleBytes(metadata, windowWidth: 400, windowCenter: 40);

        Assert.InRange(result[0], 120, 135);
    }

    [Fact]
    public void ConvertToGrayscaleBytes_UsesMetadataWindow_WhenNotOverridden()
    {
        var metadata = CreateSinglePixelDicom(rawPixelValue: 0, rescaleIntercept: -1024);
        metadata.WindowWidth = 400;
        metadata.WindowCenter = 40;

        var result = DicomWindowRenderer.ConvertToGrayscaleBytes(metadata);

        Assert.Equal(0, result[0]);
    }

    [Fact]
    public void Resample_AveragesEachBlock_OnAHalvingReduction()
    {
        // 4x4 split into four 2x2 blocks of 0, 40, 80 and 255.
        byte[] source =
        [
            0, 0, 40, 40,
            0, 0, 40, 40,
            80, 80, 255, 255,
            80, 80, 255, 255,
        ];

        var result = DicomWindowRenderer.Resample(source, 4, 4, 2, 2);

        Assert.Equal<byte[]>([0, 40, 80, 255], result);
    }

    // Dropping pixels instead of averaging can lose a lumen that is only a few pixels across.
    [Fact]
    public void Resample_KeepsABrightPixel_ThatNearestNeighbourWouldDrop()
    {
        var source = new byte[4 * 4];
        source[(1 * 4) + 1] = 200; // Inside the first block, but not on the sampled corner.

        var result = DicomWindowRenderer.Resample(source, 4, 4, 2, 2);

        Assert.Equal(50, result[0]); // 200 / 4 pixels.
    }

    [Fact]
    public void Resample_HandlesEnlargement_WithoutReadingOutOfBounds()
    {
        byte[] source = [10, 20, 30, 40];

        var result = DicomWindowRenderer.Resample(source, 2, 2, 4, 4);

        Assert.Equal(16, result.Length);
        Assert.Equal(10, result[0]);
        Assert.Equal(40, result[^1]);
    }
}
