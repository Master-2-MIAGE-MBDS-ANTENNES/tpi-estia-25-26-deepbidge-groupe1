using System.Net.Http;
using DeepBridge.Dicom.Models;
using DeepBridge.Desktop.Infrastructure.Api.Generated;
using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Tests;

public class StenosisAnalysisViewModelTests
{
    // Client substitué : le ViewModel doit être testable sans serveur ni Avalonia.
    private sealed class FakeApiClient : IStenosisApiClient
    {
        private readonly Func<DetectStenosisRequest, DetectStenosisResponse> _respond;

        public FakeApiClient(Func<DetectStenosisRequest, DetectStenosisResponse> respond) => _respond = respond;

        public DetectStenosisRequest? LastRequest { get; private set; }

        public int Calls { get; private set; }

        public Task<DetectStenosisResponse> DetectStenosisAsync(
            DetectStenosisRequest body, CancellationToken cancellationToken = default)
        {
            Calls++;
            LastRequest = body;
            return Task.FromResult(_respond(body));
        }

        public Task<HealthResponse> GetHealthAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new HealthResponse { Status = "healthy", Model_loaded = true, Version = "2.1.0" });
    }

    // Grille 512² : les coupes partent en 256², donc le spacing envoyé vaut le double du tag.
    private static DicomMetadata Slice(double? spacing = 0.5) =>
        new()
        {
            Rows = 512,
            Columns = 512,
            PixelSpacingRow = spacing,
            PixelSpacingColumn = spacing,
            PatientAgeYears = 72,
            PatientSex = "M",
            PixelData = [],
        };

    private static SideMeasurement Measurement() =>
        new()
        {
            Nascet_percent = 62.5,
            Ecst_percent = 78.1,
            D_stenosis_mm = 1.8,
            D_distal_mm = 4.8,
            D_bulb_mm = 8.2,
            Stenosis_slice_index = 2,
            Slices_measured = 6,
            Confidence = 0.8,
        };

    private static DetectStenosisResponse Response(SideMeasurement? left, SideMeasurement? right) =>
        new()
        {
            Method = DetectStenosisResponseMethod.Nascet_ecst_lumen_equivalent_diameter_v2,
            Left = left,
            Right = right,
            Recommendation_left = left is null
                ? null
                : new Recommendation
                {
                    Text = "Endartériectomie à discuter",
                    Rationale = "NASCET 50-69 %, homme symptomatique",
                    Rule_id = "sympt-50-69-male",
                    Rules_version = "1.0.0",
                    Disclaimer = "Aide à la décision, non diagnostique.",
                },
            Recommendation_right = null,
            Processed_images = 3,
            Masks = [[1], [2], [3]],
            Warnings = right is null ? ["Carotide droite non mesurable (NO_LUMEN) : rien de segmenté."] : [],
            Disclaimer = "Aide à la décision, non diagnostique.",
        };

    private static StenosisAnalysisViewModel Create(IStenosisApiClient client) =>
        new(client, _ => [0x89, 0x50, 0x4E, 0x47]);

    [Fact]
    public async Task AnalyzeAsync_SendsOnlyTheSelectedRange_WithSpacingAgeAndSex()
    {
        var client = new FakeApiClient(_ => Response(Measurement(), Measurement()));
        var vm = Create(client);
        vm.Symptomatic = true;

        await vm.AnalyzeAsync([Slice(), Slice(), Slice(), Slice(), Slice()], minSlice: 2, maxSlice: 4);

        var request = Assert.IsType<DetectStenosisRequest>(client.LastRequest);
        Assert.Equal(3, request.Images.Count);
        Assert.Equal([1.0, 1.0], request.Pixel_spacing_mm);
        Assert.True(request.Symptomatic);
        Assert.Equal(72, request.Patient_age_years);
        Assert.Equal(DetectStenosisRequestPatient_sex.M, request.Patient_sex);
    }

    [Fact]
    public async Task AnalyzeAsync_ShowsBothPercentages_AndTheRuleBehindTheRecommendation()
    {
        var vm = Create(new FakeApiClient(_ => Response(Measurement(), Measurement())));

        await vm.AnalyzeAsync([Slice(), Slice(), Slice()], minSlice: 1, maxSlice: 3);

        Assert.Contains("NASCET", vm.LeftMeasurement);
        Assert.Contains("ECST", vm.LeftMeasurement);
        Assert.Contains("sympt-50-69-male", vm.LeftRecommendation);
        Assert.Contains("1.0.0", vm.LeftRecommendation);
        Assert.NotEmpty(vm.Disclaimer);
        Assert.Empty(vm.Status);
    }

    [Fact]
    public async Task AnalyzeAsync_ReindexesTheLesionSliceOntoTheSeries()
    {
        var vm = Create(new FakeApiClient(_ => Response(Measurement(), null)));

        // Plage 10..20 de l'UI => première coupe envoyée à l'indice 9 ; lésion à l'indice 2 du
        // lot => coupe 11 dans la numérotation du curseur.
        await vm.AnalyzeAsync(Enumerable.Range(0, 30).Select(_ => Slice()).ToArray(), minSlice: 10, maxSlice: 20);

        Assert.Contains("coupe 11", vm.LeftMeasurement);
    }

    [Fact]
    public async Task AnalyzeAsync_UnmeasurableSide_IsNeverZeroPercent()
    {
        var vm = Create(new FakeApiClient(_ => Response(Measurement(), null)));

        await vm.AnalyzeAsync([Slice(), Slice()], minSlice: 1, maxSlice: 2);

        Assert.Contains("Non mesurable", vm.RightMeasurement);
        Assert.DoesNotContain("%", vm.RightMeasurement);
        Assert.Empty(vm.RightRecommendation);
        Assert.Contains("non mesurable", vm.Warnings);
    }

    [Fact]
    public async Task AnalyzeAsync_WithoutPixelSpacing_DoesNotCallTheApi()
    {
        var client = new FakeApiClient(_ => Response(Measurement(), Measurement()));
        var vm = Create(client);

        await vm.AnalyzeAsync([Slice(spacing: null), Slice(spacing: null)], minSlice: 1, maxSlice: 2);

        Assert.Equal(0, client.Calls);
        Assert.Contains("PixelSpacing", vm.Status);
        Assert.False(vm.HasResult);
    }

    [Fact]
    public async Task AnalyzeAsync_ServiceUnreachable_ReportsItWithoutThrowing()
    {
        var vm = Create(new FakeApiClient(_ => throw new HttpRequestException("Connection refused")));

        await vm.AnalyzeAsync([Slice()], minSlice: 1, maxSlice: 1);

        Assert.Contains("injoignable", vm.Status);
        Assert.False(vm.IsBusy);
        Assert.False(vm.HasResult);
    }

    [Fact]
    public async Task AnalyzeAsync_ApiError_ShowsTheContractCode()
    {
        var error = new ErrorResponse
        {
            Error = new Error { Code = ErrorCode.STENOSIS_NOT_MEASURABLE, Message = "Aucune carotide mesurable." },
        };
        var vm = Create(new FakeApiClient(_ =>
            throw new StenosisApiException<ErrorResponse>("422", 422, null, new Dictionary<string, IEnumerable<string>>(), error, null)));

        await vm.AnalyzeAsync([Slice()], minSlice: 1, maxSlice: 1);

        Assert.Contains("STENOSIS_NOT_MEASURABLE", vm.Status);
    }

    [Fact]
    public async Task MaskForSlice_MapsMasksBackOntoTheSeriesIndices()
    {
        var vm = Create(new FakeApiClient(_ => Response(Measurement(), Measurement())));

        await vm.AnalyzeAsync(Enumerable.Range(0, 10).Select(_ => Slice()).ToArray(), minSlice: 4, maxSlice: 6);

        Assert.Null(vm.MaskForSlice(2));
        Assert.Equal([1], vm.MaskForSlice(3));
        Assert.Equal([3], vm.MaskForSlice(5));
        Assert.Null(vm.MaskForSlice(6));
    }
}
