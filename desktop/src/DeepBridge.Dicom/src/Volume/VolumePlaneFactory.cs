using System.Numerics;
using DeepBridge.Dicom.Models;

namespace DeepBridge.Dicom.Volume;

public readonly record struct PlaneParameters(float AzimuthDegrees, float ElevationDegrees, float OffsetMillimetres);

public static class VolumePlaneFactory
{
    public static PlaneParameters? FromSliceLine(
        DicomMetadata slice,
        int sliceIndex,
        int sliceCount,
        Vector2 normalizedStart,
        Vector2 normalizedEnd,
        VolumeTransform transform)
    {
        normalizedStart = Vector2.Clamp(normalizedStart, Vector2.Zero, Vector2.One);
        normalizedEnd = Vector2.Clamp(normalizedEnd, Vector2.Zero, Vector2.One);
        if (Vector2.DistanceSquared(normalizedStart, normalizedEnd) < 0.0001f)
        {
            return null;
        }

        Vector3 start = Locate(slice, sliceIndex, sliceCount, normalizedStart);
        Vector3 end = Locate(slice, sliceIndex, sliceCount, normalizedEnd);
        Vector3 sliceNormal = SliceNormal(slice);
        Vector3 line = end - start;
        Vector3 normal = Vector3.Cross(line, sliceNormal);
        if (normal.LengthSquared() < 0.000001f)
        {
            return null;
        }

        normal = Vector3.Normalize(normal);
        Vector3 normalizedPoint = transform.Normalize(start);
        float normalizedOffset = -Vector3.Dot(normal, normalizedPoint);
        float elevation = MathF.Asin(Math.Clamp(normal.Y, -1f, 1f)) * 180f / MathF.PI;
        float azimuth = MathF.Atan2(normal.X, normal.Z) * 180f / MathF.PI;
        return new PlaneParameters(
            azimuth,
            elevation,
            normalizedOffset * transform.MillimetresPerRenderUnit);
    }

    private static Vector3 Locate(DicomMetadata slice, int sliceIndex, int sliceCount, Vector2 point)
    {
        float row = point.Y * Math.Max(0, slice.Rows - 1);
        float column = point.X * Math.Max(0, slice.Columns - 1);
        if (slice.ImageOrientationPatient is { Length: 6 } orientation
            && slice.ImagePositionPatient is { Length: 3 } origin)
        {
            double alongRow = column * (slice.PixelSpacingColumn ?? 1.0);
            double alongColumn = row * (slice.PixelSpacingRow ?? 1.0);
            double left = origin[0] + alongRow * orientation[0] + alongColumn * orientation[3];
            double posterior = origin[1] + alongRow * orientation[1] + alongColumn * orientation[4];
            double superior = origin[2] + alongRow * orientation[2] + alongColumn * orientation[5];
            return new Vector3((float)left, (float)superior, (float)-posterior);
        }

        float depth = sliceCount > 1 ? (float)sliceIndex / (sliceCount - 1) : 0f;
        float thickness = (float)(slice.SliceThickness > 0 ? slice.SliceThickness : 1.0);
        return new Vector3(
            column * (float)(slice.PixelSpacingColumn ?? 1.0),
            depth * thickness * Math.Max(1, slice.Rows),
            -row * (float)(slice.PixelSpacingRow ?? 1.0));
    }

    private static Vector3 SliceNormal(DicomMetadata slice)
    {
        if (slice.ImageOrientationPatient is not { Length: 6 } orientation)
        {
            return Vector3.UnitY;
        }

        var row = new Vector3((float)orientation[0], (float)orientation[2], (float)-orientation[1]);
        var column = new Vector3((float)orientation[3], (float)orientation[5], (float)-orientation[4]);
        var normal = Vector3.Cross(row, column);
        return normal.LengthSquared() > 0.000001f ? Vector3.Normalize(normal) : Vector3.UnitY;
    }
}
