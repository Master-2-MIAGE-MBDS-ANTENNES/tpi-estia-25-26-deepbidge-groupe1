using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using DeepBridge.Dicom.Imaging;
using DeepBridge.Dicom.Layout;
using DeepBridge.Dicom.Models;
using DeepBridge.Desktop.Infrastructure.Reading;

namespace DeepBridge.Desktop.Presentation.ViewModels;

public partial class DicomViewerViewModel : ObservableObject
{
    /// <summary>True until the series is read: nothing else is displayable before that.</summary>
    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _loadingStatus = string.Empty;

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

    [ObservableProperty]
    private string _patientId = string.Empty;

    [ObservableProperty]
    private string _patientProfile = string.Empty;

    [ObservableProperty]
    private string _studyDate = string.Empty;

    [ObservableProperty]
    private string _modality = string.Empty;

    /// <summary>What the slice shows, for the position gauge. Empty when the geometry is missing.</summary>
    [ObservableProperty]
    private string _orientationLabel = string.Empty;

    // Whether an increasing index moves towards the head, so the gauge stays head-up whatever
    // the acquisition direction. Null when the geometry is missing on an end slice.
    private bool? _indexIncreasesTowardHead;

    public DicomMetadata[] Dicoms { get; private set; } = [];

    public IReadOnlyList<WindowingOption> WindowingOptions { get; private set; } = [];

    /// <summary>Reads the series off the UI thread: a cervical series is 500 to 1400 files.</summary>
    public async Task LoadSeriesAsync(string folder, CancellationToken cancellationToken = default)
    {
        IsLoading = true;
        LoadingStatus = "Lecture de la série…";
        try
        {
            var slices = await Task.Run(() => DicomSeriesReader.ReadAllDicomFiles(folder), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            Initialize(slices);
        }
        finally
        {
            IsLoading = false;
        }
    }

    // Split from LoadSeries so tests can pass synthetic slices, no real file needed.
    public void Initialize(DicomMetadata[] dicoms)
    {
        Dicoms = dicoms;

        CurrentSlice = 0;
        SlicesCount = Dicoms.Length;
        WindowCenter = Dicoms.Length > 0 ? Dicoms[0].WindowCenter : 0;
        WindowWidth = Dicoms.Length > 0 ? Dicoms[0].WindowWidth : 0;
        MinSlice = 1;
        MaxSlice = Dicoms.Length;

        var first = Dicoms.Length > 0 ? Dicoms[0] : null;
        PatientId = Or(first?.PatientID, "Identifiant absent");
        PatientProfile = (first?.PatientAgeYears is int age ? $"{age} ans" : "âge inconnu")
                       + " · " + Sex(first?.PatientSex);
        StudyDate = first?.StudyDate?.ToString("d", CultureInfo.CurrentCulture) ?? "date inconnue";
        Modality = Or(first?.Modality, "modalité inconnue");

        _indexIncreasesTowardHead = Dicoms.Length > 1
            ? SliceLocator.IndexIncreasesTowardHead(Dicoms[0], Dicoms[^1])
            : null;
        OrientationLabel = first is null ? string.Empty : DescribePlane(SliceLocator.DeterminePlane(first));

        var options = new List<WindowingOption> { new("--Par default", WindowingOptionKind.Default) };
        options.AddRange(WindowingPresetService.Presets.Select(p => new WindowingOption(p.Label, WindowingOptionKind.Preset, p)));
        options.Add(new WindowingOption("Automatique", WindowingOptionKind.Automatic));
        WindowingOptions = options;
    }

    private static string Or(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    // PatientSex (0010,0040): M/F/O are the only values of the contract.
    private static string Sex(string? patientSex) => patientSex?.Trim().ToUpperInvariant() switch
    {
        "M" => "homme",
        "F" => "femme",
        "O" => "autre",
        _ => "sexe non renseigné",
    };

    private static string DescribePlane(AcquisitionPlane plane) => plane switch
    {
        AcquisitionPlane.Axial => "Vue axiale (du dessus)",
        AcquisitionPlane.Sagittal => "Vue sagittale (de profil)",
        AcquisitionPlane.Coronal => "Vue coronale (de face)",
        AcquisitionPlane.Oblique => "Vue oblique",
        _ => string.Empty,
    };

    public SliceLocator.SlicePosition GetSlicePosition() =>
        SliceLocator.Compute(CurrentSlice, MinSlice, MaxSlice, SlicesCount, _indexIncreasesTowardHead);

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
