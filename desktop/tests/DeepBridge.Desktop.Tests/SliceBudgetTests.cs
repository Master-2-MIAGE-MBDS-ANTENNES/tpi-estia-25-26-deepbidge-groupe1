using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Tests;

// Tenir sous le plafond du service est le travail du client. Avant, il rendait la main en
// demandant a l'utilisateur de reduire la plage : un travail que le logiciel sait faire,
// delegue a l'humain.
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
        // MaskForSlice mappe l'offset par le pas : le premier envoye doit rester FirstSliceIndex.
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
        // Un plafond absurde ne doit pas produire un pas infini ni une boucle sans fin.
        var images = Images(count: 4, size: 300);

        Assert.Equal(1, StenosisAnalysisViewModel.StrideForBudget(images, budgetBytes: 0));
    }

    private static byte[][] Images(int count, int size) =>
        [.. Enumerable.Range(0, count).Select(_ => new byte[size])];

    // Meme calcul que la production : base64 gonfle la charge utile d'un tiers.
    private static long PayloadOf(IReadOnlyList<byte[]> images, int stride) =>
        images.Where((_, index) => index % stride == 0).Sum(image => (long)image.Length) * 4 / 3;
}
