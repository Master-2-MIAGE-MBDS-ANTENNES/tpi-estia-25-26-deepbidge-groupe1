using DeepBridge.Dicom.Models;
using DeepBridge.Dicom.Volume;

namespace DeepBridge.Dicom.Tests;

public class VolumePointCloudBuilderTests
{
    private const int WindowWidth = 400;
    private const int WindowCenter = 40;

    // hounsfield = raw - 1024. Air stays below the window (0), tissue above it (255).
    private static DicomMetadata CreateSlice(bool[,] tissueMask, double pixelSpacing = 1.0, double sliceThickness = 1.0)
    {
        int rows = tissueMask.GetLength(0);
        int columns = tissueMask.GetLength(1);
        var pixelData = new List<byte>(rows * columns * 2);

        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                ushort rawValue = tissueMask[y, x] ? (ushort)1300 : (ushort)0;
                pixelData.Add((byte)(rawValue & 0xFF));
                pixelData.Add((byte)((rawValue >> 8) & 0xFF));
            }
        }

        return new DicomMetadata
        {
            Rows = rows,
            Columns = columns,
            BitsAllocated = 16,
            BitsStored = 16,
            PixelRepresentation = 0,
            RescaleSlope = 1,
            RescaleIntercept = -1024,
            PixelSpacingRow = pixelSpacing,
            PixelSpacingColumn = pixelSpacing,
            SliceThickness = sliceThickness,
            PixelData = pixelData,
        };
    }

    [Fact]
    public void Build_KeepsOnlyPointsAboveThreshold()
    {
        bool[,] mask =
        {
            { true, false },
            { false, false },
        };
        var slices = new[] { CreateSlice(mask) };

        var cloud = VolumePointCloudBuilder.Build(slices, 0, 0, pixelStride: 1, windowWidth: WindowWidth, windowCenter: WindowCenter);

        Assert.Equal(1, cloud.PointCount);
        Assert.Equal(1f, cloud.Intensities[0]);
    }

    [Fact]
    public void Build_ProducesNoPoints_WhenAllPixelsAreAir()
    {
        bool[,] mask =
        {
            { false, false },
            { false, false },
        };
        var slices = new[] { CreateSlice(mask) };

        var cloud = VolumePointCloudBuilder.Build(slices, 0, 0, pixelStride: 1, windowWidth: WindowWidth, windowCenter: WindowCenter);

        Assert.Equal(0, cloud.PointCount);
        Assert.Empty(cloud.Positions);
    }

    [Fact]
    public void Build_NormalizesPositions_WithinHalfUnitCube()
    {
        bool[,] mask =
        {
            { true, true },
            { true, true },
        };
        var slices = Enumerable.Range(0, 4).Select(_ => CreateSlice(mask)).ToArray();

        var cloud = VolumePointCloudBuilder.Build(slices, 0, 3, pixelStride: 1, windowWidth: WindowWidth, windowCenter: WindowCenter);

        Assert.NotEmpty(cloud.Positions);
        foreach (var coordinate in cloud.Positions)
        {
            Assert.InRange(coordinate, -0.5f, 0.5f);
        }
    }

    [Fact]
    public void Build_PositionsArray_HasThreeFloatsPerPoint()
    {
        bool[,] mask =
        {
            { true, true },
            { true, true },
        };
        var slices = new[] { CreateSlice(mask) };

        var cloud = VolumePointCloudBuilder.Build(slices, 0, 0, pixelStride: 1, windowWidth: WindowWidth, windowCenter: WindowCenter);

        Assert.Equal(cloud.PointCount * 3, cloud.Positions.Length);
    }

    [Fact]
    public void Build_ClampsOutOfRangeSliceIndices()
    {
        bool[,] mask = { { true } };
        var slices = new[] { CreateSlice(mask), CreateSlice(mask) };

        var cloud = VolumePointCloudBuilder.Build(slices, minSlice: -5, maxSlice: 50, pixelStride: 1, windowWidth: WindowWidth, windowCenter: WindowCenter);

        Assert.Equal(2, cloud.PointCount);
    }

    // A full CHU series is ~570 slices of 512x512: at the requested stride that is ~37M points,
    // minutes of work and hundreds of MB. The stride has to widen on its own.
    [Fact]
    public void Build_WidensStride_WhenTheRequestedRangeWouldBlowUp()
    {
        bool[,] mask = new bool[256, 256];
        for (int y = 0; y < 256; y++)
        {
            for (int x = 0; x < 256; x++)
            {
                mask[y, x] = true;
            }
        }

        var slices = Enumerable.Range(0, 400).Select(_ => CreateSlice(mask)).ToArray();

        var cloud = VolumePointCloudBuilder.Build(
            slices, 0, 399, pixelStride: 1, windowWidth: WindowWidth, windowCenter: WindowCenter);

        // Every pixel is tissue, so without the guard this would be 400 * 256 * 256 = 26M points.
        Assert.InRange(cloud.PointCount, 1, 4_000_000);
    }

    [Fact]
    public void Build_Throws_WhenSlicesEmpty()
    {
        Assert.Throws<ArgumentException>(() => VolumePointCloudBuilder.Build([], 0, 0));
    }
}
