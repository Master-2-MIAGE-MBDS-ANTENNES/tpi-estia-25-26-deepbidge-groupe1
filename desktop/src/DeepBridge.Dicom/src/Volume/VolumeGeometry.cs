using System.Numerics;

namespace DeepBridge.Dicom.Volume;

public readonly record struct VolumeTransform(Vector3 Centre, float MillimetresPerRenderUnit)
{
    public static VolumeTransform Identity { get; } = new(Vector3.Zero, 1f);

    public Vector3 Normalize(Vector3 patientRenderPosition) =>
        (patientRenderPosition - Centre) / Math.Max(MillimetresPerRenderUnit, float.Epsilon);
}

public sealed record VolumeMask(int SliceIndex, int Width, int Height, bool[] Pixels)
{
    public bool Contains(int x, int y) =>
        x >= 0 && x < Width && y >= 0 && y < Height && Pixels[(y * Width) + x];
}

public readonly record struct VolumeClippingPlane(Vector3 Normal, float Offset)
{
    public float SignedDistance(Vector3 point) => Vector3.Dot(Normal, point) + Offset;
    public VolumeClippingPlane Flipped() => new(-Normal, -Offset);
}
