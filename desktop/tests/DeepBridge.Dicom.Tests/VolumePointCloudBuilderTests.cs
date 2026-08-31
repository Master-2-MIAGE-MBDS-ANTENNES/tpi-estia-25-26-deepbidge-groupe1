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
        Assert.InRange(cloud.PointCount, 1, VolumePointCloudBuilder.DefaultPointBudget);
    }

    [Fact]
    public void Build_MaximumQuality_KeepsOnePointPerDicomPixel()
    {
        bool[,] mask = new bool[4, 4];
        for (int row = 0; row < 4; row++)
        {
            for (int column = 0; column < 4; column++)
            {
                mask[row, column] = true;
            }
        }

        var slices = new[] { CreateSlice(mask) };
        var coarse = VolumePointCloudBuilder.Build(
            slices, 0, 0, pixelStride: 2, windowWidth: WindowWidth,
            windowCenter: WindowCenter, pointBudget: 4_000_000);
        var maximum = VolumePointCloudBuilder.Build(
            slices, 0, 0, pixelStride: 1, windowWidth: WindowWidth,
            windowCenter: WindowCenter, pointBudget: null);

        Assert.Equal(4, coarse.PointCount);
        Assert.Equal(2, coarse.SamplingStride);
        Assert.Equal(16, maximum.PointCount);
        Assert.Equal(1, maximum.SamplingStride);
    }

    [Fact]
    public void Build_StopsWhenCancellationIsRequested()
    {
        bool[,] mask = { { true } };
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => VolumePointCloudBuilder.Build(
            [CreateSlice(mask)], 0, 0, pixelStride: 1,
            windowWidth: WindowWidth, windowCenter: WindowCenter,
            pointBudget: null, cancellationToken: cancellation.Token));
    }

    // The slices are transverse: the axis they stack along is head-to-feet, and the camera
    // renders with Y up. Stack along anything else and the patient lies on their side.
    [Fact]
    public void Build_StacksSlicesAlongTheVerticalAxis_HeadTowardsPositiveY()
    {
        bool[,] mask = { { true } };
        var slices = new[] { CreateSlice(mask), CreateSlice(mask) };

        var cloud = VolumePointCloudBuilder.Build(
            slices, 0, 1, pixelStride: 1, windowWidth: WindowWidth, windowCenter: WindowCenter);

        Assert.Equal(2, cloud.PointCount);
        (float x, float y, float z) first = (cloud.Positions[0], cloud.Positions[1], cloud.Positions[2]);
        (float x, float y, float z) last = (cloud.Positions[3], cloud.Positions[4], cloud.Positions[5]);

        Assert.Equal(first.x, last.x);
        Assert.Equal(first.z, last.z);
        // Slices are sorted by ascending SliceLocation, so the later one is the more superior.
        Assert.True(last.y > first.y, "The last slice must sit above the first one.");
    }

    // The point of reading ImageOrientationPatient: the head goes up because DICOM patient
    // space says +Z is towards the head, not because the slices were stacked head to feet.
    // These three acquisitions stack along three different patient axes.

    [Fact]
    public void Build_PutsTheHeadUp_OnASagittalSeries()
    {
        // Row axis towards the back, column axis towards the feet: the slice normal is left-right.
        bool[,] mask = { { true }, { true } };
        var slice = CreateSlice(mask);
        slice.ImageOrientationPatient = [0, 1, 0, 0, 0, -1];
        slice.ImagePositionPatient = [0, 0, 0];

        var cloud = VolumePointCloudBuilder.Build(
            [slice], 0, 0, pixelStride: 1, windowWidth: WindowWidth, windowCenter: WindowCenter);

        Assert.Equal(2, cloud.PointCount);
        // Row 0 is the superior end of the slice, so it has to render above row 1.
        Assert.True(cloud.Positions[1] > cloud.Positions[4], "Row 0 must sit above row 1.");
    }

    [Fact]
    public void Build_PutsTheHeadUp_OnACoronalSeries()
    {
        // Row axis to the patient's left, column axis towards the feet.
        bool[,] mask = { { true }, { true } };
        var slice = CreateSlice(mask);
        slice.ImageOrientationPatient = [1, 0, 0, 0, 0, -1];
        slice.ImagePositionPatient = [0, 0, 0];

        var cloud = VolumePointCloudBuilder.Build(
            [slice], 0, 0, pixelStride: 1, windowWidth: WindowWidth, windowCenter: WindowCenter);

        Assert.True(cloud.Positions[1] > cloud.Positions[4], "Row 0 must sit above row 1.");
    }

    [Fact]
    public void Build_PutsTheHeadUp_OnAnAxialSeries_FromSlicePositionNotSliceIndex()
    {
        bool[,] mask = { { true } };
        var inferior = CreateSlice(mask);
        inferior.ImageOrientationPatient = [1, 0, 0, 0, 1, 0];
        inferior.ImagePositionPatient = [0, 0, 0];

        var superior = CreateSlice(mask);
        superior.ImageOrientationPatient = [1, 0, 0, 0, 1, 0];
        superior.ImagePositionPatient = [0, 0, 10];

        var cloud = VolumePointCloudBuilder.Build(
            [inferior, superior], 0, 1, pixelStride: 1, windowWidth: WindowWidth, windowCenter: WindowCenter);

        Assert.True(cloud.Positions[4] > cloud.Positions[1], "The slice higher in Z must render higher.");
    }

    // Swapping two axes without negating a third mirrors the volume. Telling the left carotid
    // from the right one is the whole job, so this is not a cosmetic concern.
    [Fact]
    public void Build_DoesNotMirror_ThePatientLeftRightAxis()
    {
        bool[,] mask = { { true, true } };
        var slice = CreateSlice(mask);
        slice.ImageOrientationPatient = [1, 0, 0, 0, 1, 0]; // Column index runs to the patient's left.
        slice.ImagePositionPatient = [0, 0, 0];

        var cloud = VolumePointCloudBuilder.Build(
            [slice], 0, 0, pixelStride: 1, windowWidth: WindowWidth, windowCenter: WindowCenter);

        Assert.True(cloud.Positions[3] > cloud.Positions[0], "Patient left must stay on the +X side.");
    }

    [Fact]
    public void Build_Throws_WhenSlicesEmpty()
    {
        Assert.Throws<ArgumentException>(() => VolumePointCloudBuilder.Build([], 0, 0));
    }
}
