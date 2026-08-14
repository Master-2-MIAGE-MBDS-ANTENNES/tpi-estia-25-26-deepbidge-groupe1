using DeepBridge.Dicom.Layout;
using DeepBridge.Dicom.Models;

namespace DeepBridge.Dicom.Tests;

public class SliceLocatorTests
{
    private static DicomMetadata SliceAt(double superior, double[]? orientation = null) => new()
    {
        ImagePositionPatient = [0, 0, superior],
        ImageOrientationPatient = orientation,
    };

    [Fact]
    public void IndexIncreasesTowardHead_WhenLaterSliceIsMoreSuperior_ReturnsTrue()
    {
        var first = SliceAt(superior: 100);
        var last = SliceAt(superior: 250);

        Assert.True(SliceLocator.IndexIncreasesTowardHead(first, last));
    }

    [Fact]
    public void IndexIncreasesTowardHead_WhenLaterSliceIsMoreInferior_ReturnsFalse()
    {
        var first = SliceAt(superior: 250);
        var last = SliceAt(superior: 100);

        Assert.False(SliceLocator.IndexIncreasesTowardHead(first, last));
    }

    [Fact]
    public void IndexIncreasesTowardHead_WithoutGeometryOnEitherEnd_ReturnsNull()
    {
        var first = new DicomMetadata();
        var last = SliceAt(superior: 100);

        Assert.Null(SliceLocator.IndexIncreasesTowardHead(first, last));
    }

    [Theory]
    [InlineData(true, 1.0)]  // index increases toward the head: slice 0 is at the foot end.
    [InlineData(false, 0.0)] // index increases toward the feet: slice 0 is at the head end.
    public void Compute_OnTheFirstSlice_SitsAtTheEndOppositeTheIndexDirection(bool towardHead, double expected)
    {
        var position = SliceLocator.Compute(
            currentSlice: 0, minSlice: 0, maxSlice: 99, slicesCount: 100, towardHead);

        Assert.Equal(expected, position.MarkerFromHead, precision: 6);
    }

    [Fact]
    public void Compute_OnTheLastSlice_ReachesTheOppositeEndOfTheGauge()
    {
        var position = SliceLocator.Compute(
            currentSlice: 99, minSlice: 0, maxSlice: 99, slicesCount: 100, indexIncreasesTowardHead: true);

        Assert.Equal(0.0, position.MarkerFromHead, precision: 6);
    }

    [Fact]
    public void Compute_OnTheMiddleSlice_SitsHalfway()
    {
        var position = SliceLocator.Compute(
            currentSlice: 50, minSlice: 0, maxSlice: 100, slicesCount: 101, indexIncreasesTowardHead: true);

        Assert.Equal(0.5, position.MarkerFromHead, precision: 6);
    }

    [Fact]
    public void Compute_TheRangeBand_AlwaysHasItsStartAboveItsEnd()
    {
        var position = SliceLocator.Compute(
            currentSlice: 10, minSlice: 20, maxSlice: 80, slicesCount: 100, indexIncreasesTowardHead: true);

        Assert.True(position.RangeStartFromHead <= position.RangeEndFromHead,
            "The band's head-side edge must never render below its foot-side edge.");
    }

    [Fact]
    public void Compute_WithoutOrientation_DefaultsToIndexIncreasingTowardHead()
    {
        var withNull = SliceLocator.Compute(currentSlice: 0, minSlice: 0, maxSlice: 9, slicesCount: 10, indexIncreasesTowardHead: null);
        var withTrue = SliceLocator.Compute(currentSlice: 0, minSlice: 0, maxSlice: 9, slicesCount: 10, indexIncreasesTowardHead: true);

        Assert.Equal(withTrue.MarkerFromHead, withNull.MarkerFromHead, precision: 6);
    }

    [Fact]
    public void Compute_OnASingleSliceSeries_DoesNotDivideByZero()
    {
        var position = SliceLocator.Compute(currentSlice: 0, minSlice: 0, maxSlice: 0, slicesCount: 1, indexIncreasesTowardHead: true);

        Assert.Equal(0.0, position.MarkerFromHead);
    }

    [Theory]
    [InlineData(new[] { 1.0, 0.0, 0.0, 0.0, 1.0, 0.0 }, AcquisitionPlane.Axial)]        // rows go right, columns go posterior -> normal along superior
    [InlineData(new[] { 0.0, 1.0, 0.0, 0.0, 0.0, -1.0 }, AcquisitionPlane.Sagittal)]    // rows go posterior, columns go superior -> normal along left/right
    [InlineData(new[] { 1.0, 0.0, 0.0, 0.0, 0.0, -1.0 }, AcquisitionPlane.Coronal)]     // rows go right, columns go superior -> normal along posterior/anterior
    public void DeterminePlane_OnACanonicalAcquisition_NamesTheRightPlane(double[] orientation, AcquisitionPlane expected)
    {
        var slice = SliceAt(superior: 0, orientation);

        Assert.Equal(expected, SliceLocator.DeterminePlane(slice));
    }

    [Fact]
    public void DeterminePlane_WithoutOrientationTag_ReturnsUnknown()
    {
        var slice = new DicomMetadata();

        Assert.Equal(AcquisitionPlane.Unknown, SliceLocator.DeterminePlane(slice));
    }

    [Fact]
    public void DeterminePlane_OnATrulyObliqueAcquisition_ReturnsOblique()
    {
        // Normal split roughly evenly between axes: no single patient axis dominates.
        double[] orientation = [1.0, 0.0, 0.0, 0.0, 0.70710678, 0.70710678];

        var slice = SliceAt(superior: 0, orientation);

        Assert.Equal(AcquisitionPlane.Oblique, SliceLocator.DeterminePlane(slice));
    }
}
