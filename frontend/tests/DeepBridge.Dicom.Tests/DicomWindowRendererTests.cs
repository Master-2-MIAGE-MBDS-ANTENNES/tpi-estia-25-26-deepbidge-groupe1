using DeepBridge.Dicom.Domain.Imaging;
using DeepBridge.Dicom.Domain.Models;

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
}
