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

// Orchestrates one call to ai-api: encode the cervical range, post it, expose what to display.
// No pixel work here -- the PNG encoder is injected because encoding needs Avalonia, and the
// HTTP client is injected so this can be tested without a server.
public partial class StenosisAnalysisViewModel : ObservableObject
{
    /// <summary>Doit rester aligné sur `max_content_length_bytes` de l'API (20 Mo), avec une marge
    /// pour l'enveloppe JSON. Dépassé, le serveur répond 413 après avoir tout reçu.</summary>
    private const long MaxPayloadBytes = 18L * 1024 * 1024;

    /// <summary>Libellés des deux colonnes. Le service écrit « gauche »/« droite » dans ses
    /// avertissements : ces mêmes libellés servent à rattacher un motif à sa colonne.</summary>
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

    /// <summary>Erreur, ou message d'attente. Vide quand un résultat est affiché.</summary>
    [ObservableProperty]
    private string _status = string.Empty;

    /// <summary>Trois états : `null` = inconnu, et l'inconnu n'est jamais remplacé par « non ».</summary>
    [ObservableProperty]
    private bool? _symptomatic;

    /// <summary>Les deux carotides, gauche puis droite, dans l'ordre où le panneau les affiche.
    /// Vide tant qu'aucune analyse n'a abouti. Une seule collection : les deux côtés passent par
    /// le même gabarit et restent donc traités symétriquement.</summary>
    [ObservableProperty]
    private IReadOnlyList<CarotidSideViewModel> _sides = [];

    /// <summary>Avertissements qui ne visent aucun côté en particulier — ceux qui en visent un
    /// sont affichés dans sa colonne.</summary>
    [ObservableProperty]
    private string _warnings = string.Empty;

    [ObservableProperty]
    private string _disclaimer = string.Empty;

    [ObservableProperty]
    private string _method = string.Empty;

    /// <summary>Masques de segmentation, un par coupe envoyée. Vide tant qu'aucune analyse n'a abouti.</summary>
    public IReadOnlyList<byte[]> Masks { get; private set; } = [];

    /// <summary>Indice, dans la série, de la première coupe envoyée : les masques et les index de l'API en dépendent.</summary>
    public int FirstSliceIndex { get; private set; }

    public bool HasResult => Masks.Count > 0;

    /// <summary>Masque correspondant à une coupe de la série, ou `null` si elle n'a pas été analysée.</summary>
    public byte[]? MaskForSlice(int sliceIndex)
    {
        int offset = sliceIndex - FirstSliceIndex;
        return offset >= 0 && offset < Masks.Count ? Masks[offset] : null;
    }

    /// <param name="minSlice">Borne basse de la plage cervicale, 1-based comme dans l'UI.</param>
    /// <param name="maxSlice">Borne haute incluse, 1-based.</param>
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

        // pixel_spacing_mm est obligatoire : sans échelle, l'API répondrait 422. On le dit ici.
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
            // L'encodage PNG de la plage tenait le thread UI : sur une série entière, l'application
            // paraissait plantée pendant tout l'encodage, avant même le premier octet réseau.
            Status = $"Encodage de {last - first + 1} coupes…";
            var images = await Task.Run(
                () => slices[first..(last + 1)].Select(_encodePng).ToList(), cancellationToken);

            // Le 413 du serveur arrive après l'upload complet : on mesure avant d'envoyer, et on
            // dit combien de coupes ont été demandées plutôt que « réduisez la plage ».
            long payloadBytes = images.Sum(image => (long)image.Length) * 4 / 3;
            if (payloadBytes > MaxPayloadBytes)
            {
                Status = $"{images.Count} coupes = {payloadBytes / (1024 * 1024)} Mo, au-dessus de la "
                       + $"limite de {MaxPayloadBytes / (1024 * 1024)} Mo du service. Réduisez la plage "
                       + "(« Localiser le cou » la ramène à la région cervicale).";
                return;
            }

            // Le service mesure les aires sur les coupes envoyées, pas sur la grille du DICOM :
            // le PixelSpacing du tag décrirait une résolution que l'API ne voit jamais (#34).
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
            Present(await _client.DetectStenosisAsync(request, cancellationToken), first);
        }
        catch (StenosisApiException<ErrorResponse> exception)
        {
            Status = Describe(exception.Result.Error);
        }
        catch (StenosisApiException exception)
        {
            Status = $"Réponse inattendue du service (HTTP {exception.StatusCode}).";
        }
        catch (HttpRequestException exception)
        {
            Status = $"Service ai-api injoignable : {exception.Message}";
        }
        catch (TaskCanceledException)
        {
            Status = "Délai dépassé : le service n'a pas répondu. Réduisez la plage de coupes ou "
                   + "vérifiez que le modèle est chargé.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Present(DetectStenosisResponse response, int firstSliceIndex)
    {
        FirstSliceIndex = firstSliceIndex;
        Masks = [.. response.Masks];
        Method = response.Method.ToString().ToLowerInvariant();
        var warnings = response.Warnings;
        Sides =
        [
            Side(LeftLabel, response.Left, response.Recommendation_left, warnings, firstSliceIndex),
            Side(RightLabel, response.Right, response.Recommendation_right, warnings, firstSliceIndex),
        ];
        Warnings = string.Join(
            Environment.NewLine,
            warnings.Where(warning => !Mentions(warning, LeftLabel) && !Mentions(warning, RightLabel)));
        Disclaimer = response.Disclaimer;
        Status = string.Empty;
        OnPropertyChanged(nameof(HasResult));
    }

    private void Reset()
    {
        Masks = [];
        Sides = [];
        Method = Warnings = Disclaimer = string.Empty;
        OnPropertyChanged(nameof(HasResult));
    }

    private static CarotidSideViewModel Side(
        string label,
        SideMeasurement? measurement,
        Recommendation? recommendation,
        ICollection<string> warnings,
        int firstSliceIndex) =>
        measurement is null
            ? CarotidSideViewModel.Unmeasurable(label, Reason(label, warnings))
            : CarotidSideViewModel.Measured(label, measurement, recommendation, firstSliceIndex);

    // Un côté non mesurable garde sa colonne : sans motif, elle serait un trou muet.
    private static string Reason(string label, IEnumerable<string> warnings) =>
        warnings.FirstOrDefault(warning => Mentions(warning, label))
        ?? "Le service n'a pas précisé le motif.";

    // Le contrat ne rattache un avertissement à un côté que par le texte que le service écrit.
    // ponytail: match sur le libellé, un code par côté dans le contrat serait plus solide.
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
