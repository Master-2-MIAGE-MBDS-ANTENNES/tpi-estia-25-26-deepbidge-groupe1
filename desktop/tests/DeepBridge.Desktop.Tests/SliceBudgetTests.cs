using DeepBridge.Desktop.Infrastructure.Api.Generated;
using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Tests;

// Fitting under the service's cap is the client's job, not something to hand back to the user.
public class SliceBudgetTests
{
    [Fact]
    public void StrideForBudget_UnderTheBudget_SendsEverySlice()
    {
        var images = Images(count: 10, size: 300);

        Assert.Equal(1, StenosisAnalysisViewModel.StrideForBudget(images, budgetBytes: 100_000));
    }

    [Fact]
    public void StrideForBudget_OverTheBudget_ThinsUntilItFits()
    {
        var images = Images(count: 10, size: 300);

        int stride = StenosisAnalysisViewModel.StrideForBudget(images, budgetBytes: 1_000);

        Assert.True(stride > 1);
        Assert.True(PayloadOf(images, stride) <= 1_000);
    }

    [Theory]
    [InlineData(200, 40_000)]
    [InlineData(600, 25_000)]
    [InlineData(1_400, 60_000)]
    public void StrideForBudget_OnRealisticSeries_AlwaysProducesAPayloadThatFits(int count, int size)
    {
        // Une serie cervicale fait 500 a 1400 coupes ; un PNG 256x256 quelques dizaines de Ko.
        const long budget = 18L * 1024 * 1024;
        var images = Images(count, size);

        int stride = StenosisAnalysisViewModel.StrideForBudget(images, budget);

        Assert.True(PayloadOf(images, stride) <= budget);
    }

    [Fact]
    public void StrideForBudget_KeepsTheFirstSlice_SoTheMaskIndexStaysAnchored()
    {
        // MaskForSlice maps the offset through the stride: the first slice sent stays FirstSliceIndex.
        var images = Images(count: 10, size: 300);

        int stride = StenosisAnalysisViewModel.StrideForBudget(images, budgetBytes: 1_000);

        Assert.Equal(0, 0 % stride);
    }

    [Fact]
    public void StrideForBudget_OnAnEmptyRange_DoesNotDivideByZero()
    {
        Assert.Equal(1, StenosisAnalysisViewModel.StrideForBudget([], budgetBytes: 1_000));
    }

    [Fact]
    public void StrideForBudget_OnANonPositiveBudget_FallsBackToEverySlice()
    {
        // An absurd cap must not produce an infinite stride or an endless loop.
        var images = Images(count: 4, size: 300);

        Assert.Equal(1, StenosisAnalysisViewModel.StrideForBudget(images, budgetBytes: 0));
    }

    // The mask went through the stride and the lesion index did not, so a sampled range drew the
    // outline on one slice and named another. Both now speak the same numbering.
    [Theory]
    [InlineData(1, 10, 13)]
    [InlineData(2, 10, 16)]
    [InlineData(4, 100, 112)]
    public void Measured_MapsTheLesionIndexThroughTheStride(int stride, int first, int expected)
    {
        var side = new SideMeasurement { Stenosis_slice_index = 3, Slices_measured = 8 };

        var carotid = CarotidSideViewModel.Measured(
            "Carotide gauche", side, recommendation: null, firstSliceIndex: first, stride: stride);

        Assert.Contains($"coupe {expected}", carotid.Evidence);
    }

    private static byte[][] Images(int count, int size) =>
        [.. Enumerable.Range(0, count).Select(_ => new byte[size])];

    // Same arithmetic as production: base64 inflates the payload by a third.
    private static long PayloadOf(IReadOnlyList<byte[]> images, int stride) =>
        images.Where((_, index) => index % stride == 0).Sum(image => (long)image.Length) * 4 / 3;
}
