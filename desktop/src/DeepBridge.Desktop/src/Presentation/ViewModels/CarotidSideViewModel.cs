using System.Globalization;
using DeepBridge.Desktop.Infrastructure.Api.Generated;
using ApiRecommendation = DeepBridge.Desktop.Infrastructure.Api.Generated.Recommendation;

namespace DeepBridge.Desktop.Presentation.ViewModels;

// One carotid, ready to bind. Both columns of the panel render this same type through one
// template, so left and right cannot drift apart -- symmetry is structural, not copied XAML.
public sealed class CarotidSideViewModel
{
    private CarotidSideViewModel(string label) => Label = label;

    /// <summary>« Carotide gauche » ou « Carotide droite ». Aussi la clé de rattachement des
    /// avertissements, seul endroit où le contrat nomme le côté concerné.</summary>
    public string Label { get; }

    /// <summary>Faux quand le côté n'est pas mesurable : la colonne reste et affiche son motif,
    /// elle ne disparaît pas et n'affiche jamais 0 %.</summary>
    public bool IsMeasured { get; private init; }

    public string UnmeasurableReason { get; private init; } = string.Empty;

    /// <summary>Conduite à tenir renvoyée par l'API. C'est le seul état de synthèse affichable :
    /// il sort de la table de règles versionnée, aucun seuil n'est rejoué côté client.</summary>
    public string Recommendation { get; private init; } = string.Empty;

    public bool HasRecommendation => Recommendation.Length > 0;

    public string Rationale { get; private init; } = string.Empty;

    /// <summary>Règle et version de la table : une recommandation sans elles n'est pas auditable.</summary>
    public string Rule { get; private init; } = string.Empty;

    public string Nascet { get; private init; } = string.Empty;

    /// <summary>Toujours affiché avec NASCET, jamais à sa place (contrat 2.1.0).</summary>
    public string Ecst { get; private init; } = string.Empty;

    /// <summary>Les diamètres dont les deux pourcentages sont calculés, en millimètres.</summary>
    public string Diameters { get; private init; } = string.Empty;

    public string Confidence { get; private init; } = string.Empty;

    /// <summary>De quoi juger le résultat : coupes mesurées et coupe portant la lésion.</summary>
    public string Evidence { get; private init; } = string.Empty;

    public static CarotidSideViewModel Unmeasurable(string label, string reason) =>
        new(label) { UnmeasurableReason = reason };

    /// <param name="firstSliceIndex">Indice, dans la série, de la première coupe envoyée : les
    /// index de l'API sont relatifs au lot, l'écran ne connaît que la numérotation du curseur.</param>
    public static CarotidSideViewModel Measured(
        string label, SideMeasurement side, ApiRecommendation? recommendation, int firstSliceIndex)
    {
        var culture = CultureInfo.CurrentCulture;
        return new CarotidSideViewModel(label)
        {
            IsMeasured = true,
            Nascet = string.Format(culture, "{0:F1} %", side.Nascet_percent),
            Ecst = string.Format(culture, "{0:F1} %", side.Ecst_percent),
            Diameters = string.Format(
                culture,
                "lumière {0:F2} mm · distale {1:F2} mm · bulbe {2:F2} mm",
                side.D_stenosis_mm, side.D_distal_mm, side.D_bulb_mm),
            Confidence = string.Format(culture, "confiance {0:P0}", side.Confidence),
            Evidence = string.Format(
                culture,
                "{0} coupes mesurées · lésion sur la coupe {1}",
                side.Slices_measured, side.Stenosis_slice_index + firstSliceIndex),
            Recommendation = recommendation?.Text ?? string.Empty,
            Rationale = recommendation?.Rationale ?? string.Empty,
            Rule = recommendation is null
                ? string.Empty
                : $"Règle {recommendation.Rule_id} · table {recommendation.Rules_version}",
        };
    }
}
