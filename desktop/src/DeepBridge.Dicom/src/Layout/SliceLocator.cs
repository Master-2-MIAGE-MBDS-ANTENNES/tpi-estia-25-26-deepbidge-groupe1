using DeepBridge.Dicom.Models;

namespace DeepBridge.Dicom.Layout;

/// <summary>Le plan dans lequel la coupe a ete acquise, deduit de la normale au plan
/// (produit vectoriel des axes ligne/colonne d'`ImageOrientationPatient`).</summary>
public enum AcquisitionPlane
{
    /// <summary>Tag manquant : impossible a determiner.</summary>
    Unknown,
    Axial,
    Sagittal,
    Coronal,
    Oblique,
}

/// <summary>Calcul pur pour la vue de repere (#40) : ou se trouve la coupe courante et la
/// plage analysee le long de la serie, tete en haut quel que soit le sens d'acquisition, et
/// dans quel plan la coupe est vue. Ne connait ni Avalonia ni le rendu -- testable sans
/// environnement graphique, comme VolumePointCloudBuilder.</summary>
public static class SliceLocator
{
    /// <summary>Position normalisee (0 = tete, 1 = pieds) du curseur et de la plage analysee,
    /// pretes a etre multipliees par la hauteur en pixels du repere.</summary>
    public readonly record struct SlicePosition(double MarkerFromHead, double RangeStartFromHead, double RangeEndFromHead);

    public static SlicePosition Compute(
        int currentSlice, int minSlice, int maxSlice, int slicesCount, bool? indexIncreasesTowardHead)
    {
        if (slicesCount <= 1)
        {
            return new SlicePosition(0, 0, 0);
        }

        // Absent (tag manquant sur l'une des coupes extremes), on suppose l'indice croissant
        // vers la tete : c'est la convention la plus frequente dans le jeu de donnees, et
        // l'objectif du repere est l'ordre de grandeur, pas la precision.
        bool towardHead = indexIncreasesTowardHead ?? true;

        double FromHead(int index)
        {
            double normalized = Math.Clamp(index, 0, slicesCount - 1) / (double)(slicesCount - 1);
            return towardHead ? 1 - normalized : normalized;
        }

        double marker = FromHead(currentSlice);
        double a = FromHead(minSlice);
        double b = FromHead(maxSlice);
        return new SlicePosition(marker, Math.Min(a, b), Math.Max(a, b));
    }

    /// <summary>
    /// True si l'indice de coupe croissant avance vers la tete, false vers les pieds, null si
    /// la geometrie manque sur l'une des coupes extremes. En espace patient DICOM (LPS),
    /// `ImagePositionPatient[2]` est directement la coordonnee superieure : nul besoin des axes
    /// ligne/colonne pour cette comparaison grossiere entre deux coupes.
    /// </summary>
    public static bool? IndexIncreasesTowardHead(DicomMetadata first, DicomMetadata last)
    {
        if (first.ImagePositionPatient is not { Length: 3 } firstPosition
            || last.ImagePositionPatient is not { Length: 3 } lastPosition)
        {
            return null;
        }

        return lastPosition[2] > firstPosition[2];
    }

    /// <summary>
    /// Plan d'acquisition, pour dire a l'utilisateur ce qu'il regarde ("vue axiale, du
    /// dessus" plutot que rien). La normale au plan (produit vectoriel des axes ligne/colonne)
    /// domine un axe patient quand l'acquisition est franchement axiale, sagittale ou coronale ;
    /// sinon c'est une coupe oblique.
    /// </summary>
    public static AcquisitionPlane DeterminePlane(DicomMetadata slice)
    {
        if (slice.ImageOrientationPatient is not { Length: 6 } orientation)
        {
            return AcquisitionPlane.Unknown;
        }

        double[] row = orientation[..3];
        double[] column = orientation[3..];

        double normalLeft = (row[1] * column[2]) - (row[2] * column[1]);
        double normalPosterior = (row[2] * column[0]) - (row[0] * column[2]);
        double normalSuperior = (row[0] * column[1]) - (row[1] * column[0]);

        double left = Math.Abs(normalLeft);
        double posterior = Math.Abs(normalPosterior);
        double superior = Math.Abs(normalSuperior);

        // Une acquisition franchement transverse/sagittale/coronale a sa normale presque
        // entierement sur un seul axe patient ; en dessous, c'est une coupe oblique.
        const double dominanceThreshold = 0.8;
        if (superior >= dominanceThreshold)
        {
            return AcquisitionPlane.Axial;
        }

        if (left >= dominanceThreshold)
        {
            return AcquisitionPlane.Sagittal;
        }

        if (posterior >= dominanceThreshold)
        {
            return AcquisitionPlane.Coronal;
        }

        return AcquisitionPlane.Oblique;
    }
}
