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
    public async Task AnalyzeAsync_ExposesTheTwoSides_InPanelOrder()
    {
        var vm = Create(new FakeApiClient(_ => Response(Measurement(), Measurement())));

        await vm.AnalyzeAsync([Slice(), Slice()], minSlice: 1, maxSlice: 2);

        Assert.Equal(2, vm.Sides.Count);
        Assert.Equal("Carotide gauche", vm.Sides[0].Label);
        Assert.Equal("Carotide droite", vm.Sides[1].Label);
    }

    [Fact]
    public async Task AnalyzeAsync_ShowsBothPercentages_AndTheRuleBehindTheRecommendation()
    {
        var vm = Create(new FakeApiClient(_ => Response(Measurement(), Measurement())));

        await vm.AnalyzeAsync([Slice(), Slice(), Slice()], minSlice: 1, maxSlice: 3);

        var left = vm.Sides[0];
        Assert.Contains("62", left.Nascet);
        Assert.Contains("78", left.Ecst);
        Assert.Contains("Endartériectomie", left.Recommendation);
        Assert.Contains("sympt-50-69-male", left.Rule);
        Assert.Contains("1.0.0", left.Rule);
        Assert.NotEmpty(vm.Disclaimer);
        Assert.Empty(vm.Status);
    }

    [Fact]
    public async Task AnalyzeAsync_ShowsTheDiametersThePercentagesComeFrom()
    {
        var vm = Create(new FakeApiClient(_ => Response(Measurement(), Measurement())));

        await vm.AnalyzeAsync([Slice(), Slice()], minSlice: 1, maxSlice: 2);

        var diameters = vm.Sides[0].Diameters;
        Assert.Contains("mm", diameters);
        Assert.Contains("lumière", diameters);
        Assert.Contains("bulbe", diameters);
    }

    [Fact]
    public async Task AnalyzeAsync_FormatsConfidenceAsAPercentage()
    {
        var vm = Create(new FakeApiClient(_ => Response(Measurement(), Measurement())));

        await vm.AnalyzeAsync([Slice(), Slice()], minSlice: 1, maxSlice: 2);

        // 0.8 se lit « 80 % » : une confiance affichée « 0,80 » se confond avec un pourcentage
        // de sténose posé à côté d'elle.
        Assert.Contains("80", vm.Sides[0].Confidence);
        Assert.DoesNotContain("0,8", vm.Sides[0].Confidence);
    }

    [Fact]
    public async Task AnalyzeAsync_MeasuredSideWithoutRecommendation_ShowsNoSynthesis()
    {
        // Le contrat autorise `recommendation_right` à `null` : aucun état de synthèse ne peut
        // alors être dérivé, et aucun seuil n'est rejoué côté client pour en fabriquer un.
        var vm = Create(new FakeApiClient(_ => Response(Measurement(), Measurement())));

        await vm.AnalyzeAsync([Slice(), Slice()], minSlice: 1, maxSlice: 2);

        var right = vm.Sides[1];
        Assert.True(right.IsMeasured);
        Assert.False(right.HasRecommendation);
        Assert.Empty(right.Rule);
    }

    [Fact]
    public async Task AnalyzeAsync_ReindexesTheLesionSliceOntoTheSeries()
    {
        var vm = Create(new FakeApiClient(_ => Response(Measurement(), null)));

        // Plage 10..20 de l'UI => première coupe envoyée à l'indice 9 ; lésion à l'indice 2 du
        // lot => coupe 11 dans la numérotation du curseur.
        await vm.AnalyzeAsync(Enumerable.Range(0, 30).Select(_ => Slice()).ToArray(), minSlice: 10, maxSlice: 20);

        Assert.Contains("coupe 11", vm.Sides[0].Evidence);
    }

    [Fact]
    public async Task AnalyzeAsync_UnmeasurableSide_KeepsItsColumnAndShowsItsReason()
    {
        var vm = Create(new FakeApiClient(_ => Response(Measurement(), null)));

        await vm.AnalyzeAsync([Slice(), Slice()], minSlice: 1, maxSlice: 2);

        var right = vm.Sides[1];
        Assert.False(right.IsMeasured);
        Assert.Contains("NO_LUMEN", right.UnmeasurableReason);
        Assert.Empty(right.Nascet);
        Assert.Empty(right.Ecst);
        Assert.False(right.HasRecommendation);
        // Le motif est dans sa colonne : il ne reste pas aussi dans le bloc global.
        Assert.Empty(vm.Warnings);
    }

    [Fact]
    public async Task AnalyzeAsync_UnmeasurableSideWithoutMatchingWarning_StillSaysSomething()
    {
        var vm = Create(new FakeApiClient(_ =>
        {
            var response = Response(Measurement(), null);
            response.Warnings = [];
            return response;
        }));

        await vm.AnalyzeAsync([Slice(), Slice()], minSlice: 1, maxSlice: 2);

        Assert.NotEmpty(vm.Sides[1].UnmeasurableReason);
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
