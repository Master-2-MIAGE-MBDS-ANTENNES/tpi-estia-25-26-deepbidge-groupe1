using DeepBridge.DicomCore.Models;

namespace DeepBridge.Desktop.ViewModels;

public enum WindowingOptionKind
{
    Default,
    Automatic,
    Preset,
}

// Remplace les anciennes sentinelles de chaine ("--Par default"/"Automatique") comparees par
// egalite de texte dans DicomViewer.axaml.cs : la ComboBox ne manipule plus que des valeurs
// typees, la logique de resolution vit dans DicomViewerViewModel.ApplyWindowingOption.
public record WindowingOption(string Label, WindowingOptionKind Kind, WindowingPreset? Preset = null)
{
    public override string ToString() => Label;
}
