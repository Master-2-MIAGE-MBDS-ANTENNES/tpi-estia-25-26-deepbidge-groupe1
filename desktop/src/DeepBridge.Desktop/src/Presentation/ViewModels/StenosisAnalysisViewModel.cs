using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using DeepBridge.Dicom.Models;
using DeepBridge.Desktop.Infrastructure.Api.Generated;
using DeepBridge.Desktop.Infrastructure.Rendering;

namespace DeepBridge.Desktop.Presentation.ViewModels;

// One call to ai-api: encode the cervical range, post it, expose what to display. The PNG
// encoder is injected because encoding needs Avalonia, the client so this is testable.
public partial class StenosisAnalysisViewModel : ObservableObject
{
    /// <summary>Must stay under the API's max_content_length_bytes (128 MB), with margin for
    /// the JSON envelope.</summary>
    private const long MaxPayloadBytes = 120L * 1024 * 1024;

    /// <summary>The service writes these same labels in its warnings, which is how a warning
    /// is attached to a column.</summary>
    private const string LeftLabel = "Carotide gauche";

    private const string RightLabel = "Carotide droite";

    private readonly IStenosisApiClient _client;
    private readonly Func<DicomMetadata, byte[]> _encodePng;

    public StenosisAnalysisViewModel(IStenosisApiClient client, Func<DicomMetadata, byte[]> encodePng)
    {
        _client = client;
        _encodePng = encodePng;
    }

    [ObservableProperty]
    private bool _isBusy;

    /// <summary>Error, or waiting message. Empty when a result is shown.</summary>
    [ObservableProperty]
    private string _status = string.Empty;

    /// <summary>Three states: null is unknown, and unknown is never turned into "no".</summary>
    [ObservableProperty]
    private bool? _symptomatic;

    [ObservableProperty]
    private IReadOnlyList<CarotidSideViewModel> _sides = [];

    /// <summary>Warnings that target no side in particular.</summary>
    [ObservableProperty]
    private string _warnings = string.Empty;

    [ObservableProperty]
    private string _disclaimer = string.Empty;

    [ObservableProperty]
    private string _method = string.Empty;

    /// <summary>One per slice sent.</summary>
    public IReadOnlyList<byte[]> Masks { get; private set; } = [];

    public int FirstSliceIndex { get; private set; }

    /// <summary>Sampling step: 1 means every slice of the range was sent.</summary>
    public int Stride { get; private set; } = 1;

    public bool HasResult => Masks.Count > 0;

    /// <summary>Set after a failure, or when a non-local service is awaiting consent.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAnalyze), nameof(AnalyzeLabel))]
    private bool _canRetry;

    /// <summary>Set when the selected range no longer matches the one that was analysed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAnalyze), nameof(AnalyzeLabel))]
    private bool _rangeChanged;

    /// <summary>One button, two reasons to offer it: a failure to retry, or a new range to send.</summary>
    public bool CanAnalyze => CanRetry || RangeChanged;

    public string AnalyzeLabel => RangeChanged ? "Analyser cette plage" : "Réessayer l'analyse";

    private string _samplingWarning = string.Empty;

    private int _analysedMinSlice;

    private int _analysedMaxSlice;

    /// <summary>True once a result exists for a range the user has since moved away from.</summary>
    public bool RangeDiffersFrom(int minSlice, int maxSlice) =>
        HasResult && (minSlice != _analysedMinSlice || maxSlice != _analysedMaxSlice);

    /// <summary>The mask for a slice of the series, or null if it was not analysed.</summary>
    public byte[]? MaskForSlice(int sliceIndex)
    {
        int offset = sliceIndex - FirstSliceIndex;
        if (offset < 0 || offset % Stride != 0)
        {
            return null;
        }

        int index = offset / Stride;
        return index < Masks.Count ? Masks[index] : null;
    }

    /// <summary>
    /// Why no mask is drawn on this slice, or null when one is. A slice skipped by sampling is
    /// not a slice outside the range, and saying so is what keeps the message believable.
    /// </summary>
    public string? MissingMaskHint(int sliceIndex)
    {
        if (!HasResult || MaskForSlice(sliceIndex) is not null)
        {
            return null;
        }

        int offset = sliceIndex - FirstSliceIndex;
        if (offset < 0 || offset / Stride >= Masks.Count)
        {
            return "Coupe hors de la plage analysée";
        }

        return $"Coupe non envoyée à l'analyse — 1 coupe sur {Stride} l'a été";
    }

    /// <summary>
    /// The step that fits <paramref name="images"/> under <paramref name="budgetBytes"/> once
    /// base64-encoded (x4/3). Decimating rather than truncating keeps the anatomical coverage
    /// whole: a stenosis spans millimetres, a slice is 0.625 mm.
    /// </summary>
    public static int StrideForBudget(IReadOnlyList<byte[]> images, long budgetBytes)
    {
        long total = images.Sum(image => (long)image.Length) * 4 / 3;
        if (total <= budgetBytes || budgetBytes <= 0 || images.Count == 0)
        {
            return 1;
        }

        // ponytail: uniform step sized on the average; PNG sizes vary, so the loop checks the
        // step it got instead of trusting it.
        int stride = (int)Math.Ceiling((double)total / budgetBytes);
        while (stride < images.Count
               && images.Where((_, index) => index % stride == 0).Sum(image => (long)image.Length) * 4 / 3
                  > budgetBytes)
        {
            stride++;
        }

        return stride;
    }

    /// <param name="minSlice">Lower bound of the cervical range, 1-based as in the UI.</param>
    /// <param name="maxSlice">Upper bound, inclusive, 1-based.</param>
    public async Task AnalyzeAsync(
        DicomMetadata[] slices, int minSlice, int maxSlice, CancellationToken cancellationToken = default)
    {
        Reset();

        int first = Math.Max(0, minSlice - 1);
        int last = Math.Min(slices.Length - 1, maxSlice - 1);
        if (slices.Length == 0 || last < first)
        {
            Status = "Aucune coupe dans la plage sélectionnée.";
            return;
        }

        var reference = slices[first];
        if (reference.PixelSpacingRow is not double rowMm || reference.PixelSpacingColumn is not double columnMm)
        {
            Status = "PixelSpacing (0028,0030) absent de la série : les diamètres ne peuvent pas être "
                   + "convertis en millimètres, l'analyse est impossible.";
            return;
        }

        IsBusy = true;
        try
        {
            // Off the UI thread: encoding a whole range froze the window before the first byte.
            Status = $"Encodage de {last - first + 1} coupes…";
            var images = await Task.Run(
                () => slices[first..(last + 1)].Select(_encodePng).ToList(), cancellationToken);

            Stride = StrideForBudget(images, MaxPayloadBytes);
            if (Stride > 1)
            {
                images = [.. images.Where((_, index) => index % Stride == 0)];
                _samplingWarning = $"Plage échantillonnée : 1 coupe sur {Stride} envoyée à l'analyse "
                                 + "pour tenir dans la limite du service. La couverture anatomique est "
                                 + "entière, la résolution en z est réduite.";
            }

            // Areas are measured on the slices sent, not on the DICOM grid: the tag's
            // PixelSpacing would describe a resolution the API never sees (#34).
            var request = new DetectStenosisRequest
            {
                Images = images,
                Pixel_spacing_mm =
                [
                    rowMm * reference.Rows / AvaloniaBitmapConverter.ApiInputHeight,
                    columnMm * reference.Columns / AvaloniaBitmapConverter.ApiInputWidth,
                ],
                Symptomatic = Symptomatic,
                Patient_age_years = reference.PatientAgeYears,
                Patient_sex = ParseSex(reference.PatientSex),
            };

            Status = $"Analyse de {request.Images.Count} coupes en cours…";
            _analysedMinSlice = minSlice;
            _analysedMaxSlice = maxSlice;
            Present(await SendWithRetriesAsync(request, cancellationToken), first);
        }
        catch (StenosisApiException<ErrorResponse> exception)
        {
            Status = Describe(exception.Result.Error);
            CanRetry = true;
        }
        catch (StenosisApiException exception)
        {
            Status = $"Réponse inattendue du service (HTTP {exception.StatusCode}).";
            CanRetry = true;
        }
        catch (HttpRequestException exception)
        {
            Status = $"Service ai-api injoignable : {exception.Message}";
            CanRetry = true;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Status = "Délai dépassé : le service n'a pas répondu. Vérifiez que le modèle est chargé.";
            CanRetry = true;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private const int MaxAttempts = 3;

    // Only retries what a later attempt could fix: unavailability, timeout, server failure.
    private async Task<DetectStenosisResponse> SendWithRetriesAsync(
        DetectStenosisRequest request, CancellationToken cancellationToken)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return await _client.DetectStenosisAsync(request, cancellationToken);
            }
            catch (Exception exception) when (attempt < MaxAttempts && IsTransient(exception)
                                              && !cancellationToken.IsCancellationRequested)
            {
                Status = $"Le service n'a pas répondu, nouvelle tentative "
                       + $"({attempt + 1}/{MaxAttempts})…";
                await Task.Delay(TimeSpan.FromSeconds(2 * attempt), cancellationToken);
            }
        }
    }

    private static bool IsTransient(Exception exception) => exception switch
    {
        HttpRequestException => true,
        TaskCanceledException => true,
        StenosisApiException apiException => apiException.StatusCode >= 500,
        _ => false,
    };

    private void Present(DetectStenosisResponse response, int firstSliceIndex)
    {
        FirstSliceIndex = firstSliceIndex;
        Masks = [.. response.Masks];
        Method = response.Method.ToString().ToLowerInvariant();
        var warnings = response.Warnings;
        Sides =
        [
            Side(LeftLabel, response.Left, response.Recommendation_left, warnings, firstSliceIndex, Stride),
            Side(RightLabel, response.Right, response.Recommendation_right, warnings, firstSliceIndex, Stride),
        ];
        Warnings = string.Join(
            Environment.NewLine,
            warnings.Where(warning => !Mentions(warning, LeftLabel) && !Mentions(warning, RightLabel))
                    .Prepend(_samplingWarning)
                    .Where(warning => !string.IsNullOrEmpty(warning)));
        Disclaimer = response.Disclaimer;
        Status = string.Empty;
        OnPropertyChanged(nameof(HasResult));
    }

    private void Reset()
    {
        Masks = [];
        Sides = [];
        Stride = 1;
        CanRetry = false;
        RangeChanged = false;
        _samplingWarning = string.Empty;
        Method = Warnings = Disclaimer = string.Empty;
        OnPropertyChanged(nameof(HasResult));
    }

    private static CarotidSideViewModel Side(
        string label,
        SideMeasurement? measurement,
        Recommendation? recommendation,
        ICollection<string> warnings,
        int firstSliceIndex,
        int stride) =>
        measurement is null
            ? CarotidSideViewModel.Unmeasurable(label, Reason(label, warnings))
            : CarotidSideViewModel.Measured(label, measurement, recommendation, firstSliceIndex, stride);

    private static string Reason(string label, IEnumerable<string> warnings) =>
        warnings.FirstOrDefault(warning => Mentions(warning, label))
        ?? "Le service n'a pas précisé le motif.";

    // ponytail: the contract ties a warning to a side by its text only; a per-side code in the
    // contract would be sturdier.
    private static bool Mentions(string warning, string label) =>
        warning.Contains(label, StringComparison.OrdinalIgnoreCase);

    private static string Describe(Error error) => error.Code switch
    {
        ErrorCode.REQUEST_TOO_LARGE => "Requête trop volumineuse : réduisez la plage de coupes envoyée.",
        ErrorCode.MODEL_NOT_LOADED => "Le modèle de segmentation n'est pas chargé côté service.",
        _ => $"{error.Code} : {error.Message}",
    };

    private static DetectStenosisRequestPatient_sex? ParseSex(string patientSex) =>
        patientSex.Trim().ToUpperInvariant() switch
        {
            "M" => DetectStenosisRequestPatient_sex.M,
            "F" => DetectStenosisRequestPatient_sex.F,
            "O" => DetectStenosisRequestPatient_sex.O,
            _ => null,
        };
}
