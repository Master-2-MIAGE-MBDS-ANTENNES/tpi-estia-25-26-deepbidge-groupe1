namespace DeepBridge.Dicom.Domain.Volume;

// Positions normalized to [-0.5, 0.5] per axis, one intensity (0..1) per point.
// The renderer uploads these arrays to GPU buffers.
public class VolumePointCloud
{
    public float[] Positions { get; }
    public float[] Intensities { get; }
    public int PointCount { get; }

    public VolumePointCloud(float[] positions, float[] intensities)
    {
        if (positions.Length != intensities.Length * 3)
        {
            throw new ArgumentException("positions must hold exactly 3 floats (x, y, z) per intensity.", nameof(positions));
        }

        Positions = positions;
        Intensities = intensities;
        PointCount = intensities.Length;
    }
}
