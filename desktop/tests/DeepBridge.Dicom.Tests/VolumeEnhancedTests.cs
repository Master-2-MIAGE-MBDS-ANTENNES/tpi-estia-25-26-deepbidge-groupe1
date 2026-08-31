using System.Numerics;
using DeepBridge.Dicom.Models;
using DeepBridge.Dicom.Volume;

namespace DeepBridge.Dicom.Tests;

public class VolumeEnhancedTests
{
    [Fact]
    public void PreserveAllVoxels_KeepsAirAndPhysicalHu()
    {
        var slice = CreateSlice(0, 1300);
        var cloud = VolumePointCloudBuilder.Build(
            [slice], 0, 0, pixelStride: 1, preserveAllVoxels: true);

        Assert.Equal(2, cloud.PointCount);
        Assert.Equal([-1024f, 276f], cloud.HounsfieldValues);
        Assert.Equal([0f, 0f], cloud.SliceCoordinates);
    }

    [Fact]
    public void MaskPoints_UseSameNormalizedSpaceAndSourceSlice()
    {
        var slice = CreateSlice(1300, 1300);
        var mask = new VolumeMask(0, 1, 1, [true]);
        var cloud = VolumePointCloudBuilder.Build(
            [slice], 0, 0, pixelStride: 1, preserveAllVoxels: true, masks: [mask]);

        Assert.Equal(1, cloud.CarotidPointCount);
        Assert.Equal(0f, cloud.CarotidSliceCoordinates[0]);
        Assert.All(cloud.CarotidPositions, coordinate => Assert.InRange(coordinate, -0.5f, 0.5f));
    }

    [Fact]
    public void PlaneFromHorizontalAxialLine_HasExpectedOrientation()
    {
        var slice = CreateSlice(1300, 1300);
        slice.Rows = 2;
        slice.ImageOrientationPatient = [1, 0, 0, 0, 1, 0];
        slice.ImagePositionPatient = [0, 0, 0];

        var plane = VolumePlaneFactory.FromSliceLine(
            slice, 0, 1, new Vector2(0, 0.5f), new Vector2(1, 0.5f),
            new VolumeTransform(Vector3.Zero, 100f));

        Assert.NotNull(plane);
        Assert.InRange(Math.Abs(plane.Value.ElevationDegrees), 0, 0.001f);
        Assert.InRange(Math.Abs(plane.Value.AzimuthDegrees), 0, 0.001f);
    }

    [Fact]
    public void PlaneFromDegenerateLine_IsRejected()
    {
        var slice = CreateSlice(1300, 1300);
        Assert.Null(VolumePlaneFactory.FromSliceLine(
            slice, 0, 1, new Vector2(0.5f), new Vector2(0.501f), VolumeTransform.Identity));
    }

    private static DicomMetadata CreateSlice(params ushort[] stored)
    {
        var bytes = new List<byte>();
        foreach (ushort value in stored)
        {
            bytes.Add((byte)value);
            bytes.Add((byte)(value >> 8));
        }

        return new DicomMetadata
        {
            Rows = 1,
            Columns = stored.Length,
            BitsAllocated = 16,
            BitsStored = 16,
            PixelRepresentation = 0,
            RescaleSlope = 1,
            RescaleIntercept = -1024,
            WindowCenter = 40,
            WindowWidth = 400,
            PixelSpacingRow = 1,
            PixelSpacingColumn = 1,
            SliceThickness = 1,
            PixelData = bytes,
        };
    }
}
