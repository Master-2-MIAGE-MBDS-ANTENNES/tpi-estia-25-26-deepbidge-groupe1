using System.Runtime.InteropServices;
using DeepBridge.Dicom.Imaging;
using DeepBridge.Dicom.Layout;
using DeepBridge.Dicom.Models;

namespace DeepBridge.Dicom.Volume;

/// <summary>Le plan affiché en 2D : celui de l'acquisition, ou l'un des deux reconstruits (#52).</summary>
public enum ReslicePlane
{
    /// <summary>Le plan acquis, affiché tel quel. Toute la série du jeu de données est axiale.</summary>
    Axial,
    Sagittal,
    Coronal,
}

/// <summary>Une image reconstruite, et la taille physique d'un de ses pixels — qui n'est pas
/// carré hors du plan acquis : l'écart entre coupes n'est pas le pas de la grille dans le plan.
/// Sans ce rapport, l'image s'afficherait écrasée ou étirée.</summary>
public readonly record struct Reslice(
    byte[] Grayscale, int Width, int Height, double PixelWidthMm, double PixelHeightMm);

/// <summary>
/// Reconstruction multi-plan (#52) par réindexation du volume : le pixel (x, y) d'un plan
/// sagittal ou coronal est un pixel existant d'une coupe acquise, jamais un pixel interpolé.
/// Ne connaît ni Avalonia ni le rendu — testable sans environnement graphique, comme
/// `VolumePointCloudBuilder` et `SliceLocator`.
/// </summary>
/// <remarks>
/// ponytail: réindexation valable parce que les coupes sont axiales, parallèles et régulièrement
/// espacées — c'est le cas de tout le jeu de données (`docs/DATASET.md`). `CanReslice` le vérifie
/// et l'interface se tait quand c'est faux, plutôt que de reconstruire une image fausse. Un plan
/// oblique arbitraire demanderait un rééchantillonnage trilinéaire depuis
/// `ImagePositionPatient`/`ImageOrientationPatient`, comme le fait `VolumePointCloudBuilder`.
/// </remarks>
public static class MprResampler
{
    /// <summary>Vrai quand la série se prête à la réindexation. Faux : le plan acquis reste le
    /// seul affichable, et c'est plus honnête qu'une reconstruction devinée.</summary>
    public static bool CanReslice(DicomMetadata[] slices) =>
        slices.Length > 1
        && slices[0].Rows > 0
        && slices[0].Columns > 0
        && SliceLocator.DeterminePlane(slices[0]) == AcquisitionPlane.Axial;

    /// <summary>Nombre d'images navigables dans ce plan.</summary>
    public static int Count(DicomMetadata[] slices, ReslicePlane plane) => plane switch
    {
        // Une image sagittale par colonne du plan acquis, une coronale par ligne.
        ReslicePlane.Sagittal => slices.Length == 0 ? 0 : slices[0].Columns,
        ReslicePlane.Coronal => slices.Length == 0 ? 0 : slices[0].Rows,
        _ => slices.Length,
    };

    /// <summary>
    /// L'image du plan `plane` à l'index `index`, tête en haut quel que soit le sens
    /// d'acquisition — même garantie que la jauge de #40 et que la vue 3D de #38/#39.
    /// </summary>
    /// <remarks>
    /// Les axes horizontaux gardent la convention déjà à l'écran sur le plan acquis : en coronal,
    /// x parcourt les colonnes, donc la gauche du patient reste du même côté de l'image qu'en
    /// axial. Gauche/droite n'est pas cosmétique quand tout l'objet est de distinguer une
    /// carotide de l'autre.
    /// </remarks>
    public static Reslice Build(
        DicomMetadata[] slices,
        ReslicePlane plane,
        int index,
        int? windowWidth = null,
        int? windowCenter = null)
    {
        if (plane == ReslicePlane.Axial)
        {
            throw new ArgumentException(
                "Le plan acquis s'affiche tel quel, il n'a rien à reconstruire.", nameof(plane));
        }

        if (slices.Length == 0)
        {
            throw new ArgumentException("slices must not be empty.", nameof(slices));
        }

        var reference = slices[0];
        int width = plane == ReslicePlane.Sagittal ? reference.Rows : reference.Columns;
        int height = slices.Length;
        index = Math.Clamp(index, 0, Count(slices, plane) - 1);

        bool towardHead = SliceLocator.IndexIncreasesTowardHead(slices[0], slices[^1]) ?? true;
        int expectedBytes = reference.Rows * reference.Columns * 2;
        var grayscale = new byte[width * height];

        for (int y = 0; y < height; y++)
        {
            var slice = slices[towardHead ? height - 1 - y : y];
            if (slice.Rows != reference.Rows
                || slice.Columns != reference.Columns
                || slice.PixelData.Count < expectedBytes)
            {
                continue; // Coupe hors gabarit : une ligne noire, jamais une image décalée.
            }

            var windowing = DicomWindowRenderer.Windowing.For(slice, windowWidth, windowCenter);
            var pixelData = CollectionsMarshal.AsSpan(slice.PixelData);
            int rowOffset = y * width;

            for (int x = 0; x < width; x++)
            {
                // Sagittal : la colonne est fixée, x parcourt les lignes (avant → arrière).
                // Coronal : la ligne est fixée, x parcourt les colonnes (comme en axial).
                int pixelIndex = plane == ReslicePlane.Sagittal
                    ? (x * reference.Columns) + index
                    : (index * reference.Columns) + x;
                grayscale[rowOffset + x] = windowing.Map(pixelData, pixelIndex);
            }
        }

        // PixelSpacing est (entre lignes, entre colonnes) : l'axe horizontal du sagittal parcourt
        // les lignes, celui du coronal les colonnes. La verticale est l'écart entre coupes.
        double pixelWidthMm = plane == ReslicePlane.Sagittal
            ? reference.PixelSpacingRow ?? 1.0
            : reference.PixelSpacingColumn ?? 1.0;

        return new Reslice(grayscale, width, height, pixelWidthMm, SliceSpacingMm(slices));
    }

    /// <summary>
    /// L'écart réel entre deux coupes, moyenné sur toute la série. `SliceThickness` n'est
    /// l'espacement que sans recouvrement ni trou, d'où le repli seulement.
    /// </summary>
    private static double SliceSpacingMm(DicomMetadata[] slices)
    {
        if (slices.Length > 1
            && slices[0].ImagePositionPatient is [_, _, var firstSuperior]
            && slices[^1].ImagePositionPatient is [_, _, var lastSuperior])
        {
            double spacing = Math.Abs(lastSuperior - firstSuperior) / (slices.Length - 1);
            if (spacing > 0)
            {
                return spacing;
            }
        }

        return slices[0].SliceThickness > 0 ? slices[0].SliceThickness : 1.0;
    }
}
