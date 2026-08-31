namespace DeepBridge.Dicom.Volume;

// GPU-ready sampled volume. Positions are normalized to a unit cube; HU and source-slice
// coordinates remain physical so display settings and clipping never require a rebuild.
public class VolumePointCloud
{
    public float[] Positions { get; }
    public float[] Intensities { get; }
    public float[] HounsfieldValues { get; }
    public float[] SliceCoordinates { get; }
    public float[] CarotidPositions { get; }
    public float[] CarotidSliceCoordinates { get; }
    public VolumeTransform Transform { get; }
    public int PointCount { get; }
    public int SamplingStride { get; }
    public int CarotidPointCount => CarotidPositions.Length / 3;

    public VolumePointCloud(float[] positions, float[] intensities)
        : this(positions, intensities, intensities, new float[intensities.Length], [], [], VolumeTransform.Identity, 1)
    {
    }

    public VolumePointCloud(
        float[] positions,
        float[] intensities,
        float[] hounsfieldValues,
        float[] sliceCoordinates,
        float[] carotidPositions,
        float[] carotidSliceCoordinates,
        VolumeTransform transform,
        int samplingStride = 1)
    {
        if (positions.Length != intensities.Length * 3)
        {
            throw new ArgumentException("positions must hold exactly 3 floats per intensity.", nameof(positions));
        }

        if (hounsfieldValues.Length != intensities.Length || sliceCoordinates.Length != intensities.Length)
        {
            throw new ArgumentException("HU and slice-coordinate arrays must contain one value per point.");
        }

        if (carotidPositions.Length % 3 != 0 || carotidSliceCoordinates.Length * 3 != carotidPositions.Length)
        {
            throw new ArgumentException("Carotid positions and slice coordinates must have matching lengths.");
        }

        Positions = positions;
        Intensities = intensities;
        HounsfieldValues = hounsfieldValues;
        SliceCoordinates = sliceCoordinates;
        CarotidPositions = carotidPositions;
        CarotidSliceCoordinates = carotidSliceCoordinates;
        Transform = transform;
        PointCount = intensities.Length;
        SamplingStride = Math.Max(1, samplingStride);
    }
}
