using DeepBridge.Dicom.Imaging;
using DeepBridge.Dicom.Models;

namespace DeepBridge.Dicom.Tests;

public class HounsfieldValueTests
{
    [Fact]
    public void ConvertToHounsfieldValues_AppliesUnsignedRescale()
    {
        var metadata = Slice(stored: 1100, signed: false, bitsStored: 16, slope: 1, intercept: -1024);
        Assert.Equal(76f, DicomWindowRenderer.ConvertToHounsfieldValues(metadata)[0]);
    }

    [Fact]
    public void ConvertToHounsfieldValues_SignExtendsStoredValue()
    {
        var metadata = Slice(stored: 3996, signed: true, bitsStored: 12, slope: 2, intercept: 10);
        Assert.Equal(-190f, DicomWindowRenderer.ConvertToHounsfieldValues(metadata)[0]);
    }

    private static DicomMetadata Slice(ushort stored, bool signed, int bitsStored, double slope, double intercept) =>
        new()
        {
            Rows = 1,
            Columns = 1,
            BitsAllocated = 16,
            BitsStored = bitsStored,
            PixelRepresentation = signed ? 1 : 0,
            RescaleSlope = slope,
            RescaleIntercept = intercept,
            PixelData = [(byte)stored, (byte)(stored >> 8)],
        };
}
