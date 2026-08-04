using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using DeepBridge.DicomCore.Imaging;
using DeepBridge.DicomCore.Models;
using DeepBridge.DicomCore.Reading;

namespace DeepBridge.Desktop.ViewModels;

public partial class DicomViewerViewModel : ObservableObject
{
    [ObservableProperty]
    private int _currentSlice;

    [ObservableProperty]
    private int _slicesCount;

    [ObservableProperty]
    private int _windowWidth;

    [ObservableProperty]
    private int _windowCenter;

    [ObservableProperty]
    private int _minSlice;

    [ObservableProperty]
    private int _maxSlice;

    public DicomMetadata[] Dicoms { get; private set; } = [];

    public IReadOnlyList<WindowingOption> WindowingOptions { get; private set; } = [];

    public void LoadSeries(string folder) => Initialize(DicomSeriesReader.ReadAllDicomFiles(folder));

    // Separee de LoadSeries pour rester testable avec des DicomMetadata synthetiques, sans
    // dependre d'un fichier DICOM reel (meme raisonnement que DicomSeriesReader.OrderAsValidatedSeries).
    public void Initialize(DicomMetadata[] dicoms)
    {
        Dicoms = dicoms;

        CurrentSlice = 0;
        SlicesCount = Dicoms.Length;
        WindowCenter = Dicoms.Length > 0 ? Dicoms[0].WindowCenter : 0;
        WindowWidth = Dicoms.Length > 0 ? Dicoms[0].WindowWidth : 0;
        MinSlice = 1;
        MaxSlice = Dicoms.Length;

        var options = new List<WindowingOption> { new("--Par default", WindowingOptionKind.Default) };
        options.AddRange(WindowingPresetService.Presets.Select(p => new WindowingOption(p.Label, WindowingOptionKind.Preset, p)));
        options.Add(new WindowingOption("Automatique", WindowingOptionKind.Automatic));
        WindowingOptions = options;
    }

    public void ResetSelection()
    {
        MinSlice = 1;
        MaxSlice = Dicoms.Length;
        WindowCenter = Dicoms[CurrentSlice].WindowCenter;
        WindowWidth = Dicoms[CurrentSlice].WindowWidth;
    }

    public void ApplyWindowingOption(WindowingOption option)
    {
        switch (option.Kind)
        {
            case WindowingOptionKind.Default:
                WindowWidth = Dicoms[CurrentSlice].WindowWidth;
                WindowCenter = Dicoms[CurrentSlice].WindowCenter;
                break;
            case WindowingOptionKind.Automatic:
                var automatic = WindowingPresetService.GetAutomaticPreset(Dicoms[CurrentSlice]);
                WindowWidth = automatic.Width;
                WindowCenter = automatic.Center;
                break;
            case WindowingOptionKind.Preset:
                if (option.Preset is not null)
                {
                    WindowWidth = option.Preset.Width;
                    WindowCenter = option.Preset.Center;
                }
                break;
        }
    }

    public void ApplyNeckDetectionResult(NeckDetectionResult result)
    {
        CurrentSlice = result.BestSlice;
        MinSlice = result.NeckTop;
        MaxSlice = result.NeckBottom;
    }
}
