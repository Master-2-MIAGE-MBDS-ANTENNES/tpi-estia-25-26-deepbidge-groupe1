namespace DeepBridge.DicomCore.Volume;

// Nuage de points 3D issu d'une serie DICOM : positions normalisees dans [-0.5, 0.5]
// sur chaque axe, une intensite (0..1) par point. Pas de dependance graphique : c'est
// au renderer (apps/desktop) de charger ces tableaux dans des buffers GPU.
public class VolumePointCloud
{
    public float[] Positions { get; }
    public float[] Intensities { get; }
    public int PointCount { get; }

    public VolumePointCloud(float[] positions, float[] intensities)
    {
        if (positions.Length != intensities.Length * 3)
        {
            throw new ArgumentException("positions doit contenir exactement 3 flottants (x, y, z) par intensite.", nameof(positions));
        }

        Positions = positions;
        Intensities = intensities;
        PointCount = intensities.Length;
    }
}
