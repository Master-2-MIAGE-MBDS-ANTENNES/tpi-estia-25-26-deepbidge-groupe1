using DeepBridge.Dicom.Models;
using DeepBridge.Dicom.Volume;

namespace DeepBridge.Dicom.Tests;

public class MprResamplerTests
{
    private const int Rows = 4;
    private const int Columns = 5;

    // Orientation axiale canonique : lignes vers la gauche du patient, colonnes vers l'arrière.
    private static readonly double[] AxialOrientation = [1, 0, 0, 0, 1, 0];

    /// <summary>Une coupe noire, sauf un pixel blanc si `white` est donné. Le fenêtrage
    /// (centre 500, largeur 1000) fait du 0 du noir et du 2000 du blanc.</summary>
    private static DicomMetadata Slice(double superior, (int Row, int Column)? white = null)
    {
        var pixelData = new List<byte>(new byte[Rows * Columns * 2]);
        if (white is { } spot)
        {
            int offset = ((spot.Row * Columns) + spot.Column) * 2;
            pixelData[offset] = 0xD0;     // 2000 = 0x07D0, petit-boutiste
            pixelData[offset + 1] = 0x07;
        }

        return new DicomMetadata
        {
            Rows = Rows,
            Columns = Columns,
            BitsAllocated = 16,
            BitsStored = 16,
            RescaleSlope = 1,
            WindowCenter = 500,
            WindowWidth = 1000,
            PixelSpacingRow = 0.5,
            PixelSpacingColumn = 0.5,
            SliceThickness = 2,
            PixelData = pixelData,
            ImageOrientationPatient = AxialOrientation,
            ImagePositionPatient = [0, 0, superior],
        };
    }

    // Trois coupes, l'indice croissant vers la tête : la dernière est la plus supérieure.
    private static DicomMetadata[] Series((int Row, int Column) white, int inSlice) =>
        [
            Slice(0, inSlice == 0 ? white : null),
            Slice(2, inSlice == 1 ? white : null),
            Slice(4, inSlice == 2 ? white : null),
        ];

    [Fact]
    public void CanReslice_OnAnAxialSeries_IsTrue()
    {
        Assert.True(MprResampler.CanReslice(Series((0, 0), inSlice: 0)));
    }

    [Fact]
    public void CanReslice_OnASagittalAcquisition_IsFalse()
    {
        var slices = Series((0, 0), inSlice: 0);
        foreach (var slice in slices)
        {
            slice.ImageOrientationPatient = [0, 1, 0, 0, 0, -1];
        }

        Assert.False(MprResampler.CanReslice(slices));
    }

    [Fact]
    public void CanReslice_OnASingleSlice_IsFalse()
    {
        Assert.False(MprResampler.CanReslice([Slice(0)]));
    }

    [Theory]
    [InlineData(ReslicePlane.Sagittal, Rows)]    // largeur = les lignes du plan acquis
    [InlineData(ReslicePlane.Coronal, Columns)]  // largeur = ses colonnes
    public void Build_HasOneRowPerAcquiredSlice(ReslicePlane plane, int expectedWidth)
    {
        var reslice = MprResampler.Build(Series((0, 0), inSlice: 0), plane, index: 0);

        Assert.Equal(expectedWidth, reslice.Width);
        Assert.Equal(3, reslice.Height);
        Assert.Equal(reslice.Width * reslice.Height, reslice.Grayscale.Length);
    }

    [Fact]
    public void Build_Sagittal_PutsThePixelWhereItsRowAndSliceSayIt()
    {
        // Pixel blanc en (ligne 1, colonne 3) de la coupe la plus supérieure.
        var reslice = MprResampler.Build(Series((1, 3), inSlice: 2), ReslicePlane.Sagittal, index: 3);

        // Tête en haut : la coupe la plus supérieure est la ligne 0 de l'image reconstruite,
        // et l'axe horizontal y parcourt les lignes du plan acquis.
        Assert.Equal(255, reslice.Grayscale[(0 * reslice.Width) + 1]);
        Assert.Equal(1, reslice.Grayscale.Count(intensity => intensity > 0));
    }

    [Fact]
    public void Build_Coronal_PutsThePixelWhereItsColumnAndSliceSayIt()
    {
        var reslice = MprResampler.Build(Series((1, 3), inSlice: 2), ReslicePlane.Coronal, index: 1);

        // L'axe horizontal du coronal parcourt les colonnes : la gauche du patient reste du même
        // côté de l'image qu'en axial.
        Assert.Equal(255, reslice.Grayscale[(0 * reslice.Width) + 3]);
        Assert.Equal(1, reslice.Grayscale.Count(intensity => intensity > 0));
    }

    [Fact]
    public void Build_WhenIndexIncreasesTowardTheFeet_StillPutsTheHeadOnTop()
    {
        // Même volume, sens d'acquisition inversé : la première coupe est la plus supérieure.
        DicomMetadata[] slices =
        [
            Slice(4, (1, 3)),
            Slice(2),
            Slice(0),
        ];

        var reslice = MprResampler.Build(slices, ReslicePlane.Coronal, index: 1);

        Assert.Equal(255, reslice.Grayscale[(0 * reslice.Width) + 3]);
    }

    [Fact]
    public void Build_ReportsPixelsThatAreNotSquare()
    {
        var reslice = MprResampler.Build(Series((0, 0), inSlice: 0), ReslicePlane.Coronal, index: 0);

        Assert.Equal(0.5, reslice.PixelWidthMm, precision: 6);
        // Écart réel entre coupes (4 mm sur 2 intervalles), pas SliceThickness.
        Assert.Equal(2.0, reslice.PixelHeightMm, precision: 6);
    }

    [Fact]
    public void Build_WithoutSlicePositions_FallsBackToSliceThickness()
    {
        var slices = Series((0, 0), inSlice: 0);
        foreach (var slice in slices)
        {
            slice.ImagePositionPatient = null;
        }

        var reslice = MprResampler.Build(slices, ReslicePlane.Coronal, index: 0);

        Assert.Equal(2.0, reslice.PixelHeightMm, precision: 6);
    }

    [Fact]
    public void Build_OnASliceOfAnotherSize_LeavesItBlackRatherThanShiftingTheImage()
    {
        var slices = Series((1, 3), inSlice: 2);
        slices[1].Columns = Columns + 1;

        var reslice = MprResampler.Build(slices, ReslicePlane.Coronal, index: 1);

        Assert.Equal(255, reslice.Grayscale[(0 * reslice.Width) + 3]);
        Assert.All(
            Enumerable.Range(0, reslice.Width),
            x => Assert.Equal(0, reslice.Grayscale[(1 * reslice.Width) + x]));
    }

    [Fact]
    public void Build_OutOfRangeIndex_IsClampedRatherThanThrowing()
    {
        var reslice = MprResampler.Build(Series((0, 0), inSlice: 0), ReslicePlane.Coronal, index: 999);

        Assert.Equal(Columns, reslice.Width);
    }

    [Fact]
    public void Build_OnTheAcquiredPlane_Throws()
    {
        Assert.Throws<ArgumentException>(
            () => MprResampler.Build(Series((0, 0), inSlice: 0), ReslicePlane.Axial, index: 0));
    }
}
