using DeepBridge.Dicom.Domain.Models;

namespace DeepBridge.Desktop.Presentation.ViewModels;

public enum WindowingOptionKind
{
    Default,
    Automatic,
    Preset,
}

// Replaces string sentinels compared by text equality in the view.
// Resolution logic lives in DicomViewerViewModel.ApplyWindowingOption.
public record WindowingOption(string Label, WindowingOptionKind Kind, WindowingPreset? Preset = null)
{
    public override string ToString() => Label;
}
