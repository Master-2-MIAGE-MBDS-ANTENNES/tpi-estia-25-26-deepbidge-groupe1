using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeepBridge.Dicom.Imaging;
using DeepBridge.Dicom.Layout;
using DeepBridge.Dicom.Models;
using DeepBridge.Dicom.Neck;
using DeepBridge.Desktop.Infrastructure.Api;
using DeepBridge.Desktop.Infrastructure.Reading;
using DeepBridge.Desktop.Infrastructure.Rendering;

namespace DeepBridge.Desktop.Presentation.ViewModels;

/// <summary>
/// One study on screen: the slice, its overlay, the range sent for analysis, and the volume built
/// from that same range. Everything the study page shows is a property here -- the view binds, it
/// does not compute.
/// </summary>
public partial class DicomViewerViewModel : ObservableObject
{
    /// <summary>Height of the locator track in StudyView.axaml. The gauge is positioned in
    /// fractions of it, and Bounds.Height is 0 before the first layout pass.</summary>
    public const double LocatorHeight = 140;

    /// <summary>True until the series is read: nothing else is displayable before that.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    private bool _isLoading;

    [ObservableProperty]
    private string _loadingStatus = string.Empty;

    /// <summary>What the shell's title bar shows for this study.</summary>
    public string Title => IsLoading ? "Lecture de la série…" : $"{PatientId} · {StudyDate}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SliceLabel))]
    private int _currentSlice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SliceLabel))]
    [NotifyPropertyChangedFor(nameof(SliceMaximum))]
    [NotifyPropertyChangedFor(nameof(RangeHint))]
    private int _slicesCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WindowWidthLabel))]
    private int _windowWidth;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WindowCenterLabel))]
    private int _windowCenter;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RangeHint))]
    private int _minSlice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RangeHint))]
    private int _maxSlice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    private string _patientId = string.Empty;

    [ObservableProperty]
    private string _patientProfile = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    private string _studyDate = string.Empty;

    [ObservableProperty]
    private string _modality = string.Empty;

    /// <summary>What the slice shows, for the position gauge. Empty when the geometry is missing.</summary>
    [ObservableProperty]
    private string _orientationLabel = string.Empty;

    /// <summary>The windowed slice, ready to draw.</summary>
    [ObservableProperty]
    private Bitmap? _sliceImage;

    /// <summary>The red outline over the slice, null when this slice has none.</summary>
    [ObservableProperty]
    private Bitmap? _maskImage;

    /// <summary>Why there is no outline here, when there is a result but not on this slice.</summary>
    [ObservableProperty]
    private string _maskHint = string.Empty;

    /// <summary>Display only. Hiding the overlay never changes a measurement.</summary>
    [ObservableProperty]
    private bool _showMask = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSlice))]
    [NotifyPropertyChangedFor(nameof(VolumeLabel))]
    private bool _showVolume;

    [ObservableProperty]
    private bool _locatorVisible;

    [ObservableProperty]
    private double _locatorBandTop;

    [ObservableProperty]
    private double _locatorBandHeight;

    [ObservableProperty]
    private double _locatorMarkerTop;

    /// <summary>Null means the user has not picked a preset, which is not the same as "Default".</summary>
    [ObservableProperty]
    private WindowingOption? _selectedWindowingOption;

    public bool ShowSlice => !ShowVolume;

    public string VolumeLabel => ShowVolume ? "Vue 2D" : "Vue 3D";

    public int SliceMaximum => Math.Max(1, SlicesCount - 1);

    // ponytail: still the 0-based index the slider uses, while the range boxes are 1-based.
    // Unifying the two numberings is its own change.
    public string SliceLabel => $"Coupe {CurrentSlice} sur {Math.Max(0, SlicesCount - 1)}";

    public string RangeHint => $"{MaxSlice - MinSlice + 1} coupes sur {SlicesCount}";

    public string WindowCenterLabel => $"Centre : {WindowCenter} HU";

    public string WindowWidthLabel => $"Largeur : {WindowWidth} HU";

    public StenosisAnalysisViewModel Analysis { get; }

    public Volume3DViewModel Volume { get; } = new();

    public DicomMetadata[] Dicoms { get; private set; } = [];

    public IReadOnlyList<WindowingOption> WindowingOptions { get; private set; } = [];

    public DicomViewerViewModel() : this(null)
    {
    }

    /// <param name="analysis">Substituted in tests; the real one talks to ai-api.</param>
    public DicomViewerViewModel(StenosisAnalysisViewModel? analysis)
    {
        Analysis = analysis ?? new StenosisAnalysisViewModel(
            StenosisApi.Create(),
            slice => AvaloniaBitmapConverter.EncodePng(slice, WindowWidth, WindowCenter));
    }

    /// <summary>Covers the whole life of the page: reading the series, then analysing it.</summary>
    private CancellationTokenSource? _work;

    /// <summary>
    /// Reads the series, then analyses it. The single entry point the shell calls; every failure
    /// ends up on screen rather than thrown at a caller that has no way to show it.
    /// </summary>
    public async Task OpenAsync(string folder)
    {
        _work?.Cancel();
        _work = new CancellationTokenSource();
        var cancellationToken = _work.Token;

        try
        {
            await LoadSeriesAsync(folder, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            LoadingStatus = $"Série illisible : {exception.Message}";
            IsLoading = true;
            return;
        }

        if (Dicoms.Length == 0)
        {
            LoadingStatus = "Aucune coupe lisible dans ce dossier.";
            IsLoading = true;
            return;
        }

        await AnalyzeAsync(cancellationToken);
    }

    /// <summary>
    /// Leaving the study cancels what is running: otherwise reading and analysis carry on for a
    /// page nobody looks at, and opening another study leaves two inferences competing.
    /// </summary>
    public void Cancel() => _work?.Cancel();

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

    /// <summary>Re-runs the analysis on the range currently selected, at the user's request.
    /// Bound to the only analysis button there is.</summary>
    [RelayCommand]
    private async Task AnalyzeNowAsync()
    {
        _work?.Cancel();
        _work = new CancellationTokenSource();
        await AnalyzeAsync(_work.Token, userAsked: true);
    }

    // Split from LoadSeries so tests can pass synthetic slices, no real file needed.
    public void Initialize(DicomMetadata[] dicoms)
    {
        Dicoms = dicoms;
        _initializing = true;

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

        var options = new List<WindowingOption> { new("Par défaut (valeurs du fichier)", WindowingOptionKind.Default) };
        options.AddRange(WindowingPresetService.Presets.Select(p => new WindowingOption(p.Label, WindowingOptionKind.Preset, p)));
        options.Add(new WindowingOption("Automatique", WindowingOptionKind.Automatic));
        WindowingOptions = options;

        _initializing = false;
        Render();
    }

    // Whether an increasing index moves towards the head, so the gauge stays head-up whatever
    // the acquisition direction. Null when the geometry is missing on an end slice.
    private bool? _indexIncreasesTowardHead;

    /// <summary>Set while Initialize seeds a dozen properties: each one would otherwise redraw
    /// against a half-built state. Initialize renders once, at the end.</summary>
    private bool _initializing;

    /// <summary>The one place pixels are produced. Every property that changes what the slice
    /// looks like calls it from its generated On...Changed hook.</summary>
    private void Render()
    {
        if (_initializing)
        {
            return;
        }

        var slice = Dicoms.Length > 0 && CurrentSlice >= 0 && CurrentSlice < Dicoms.Length
            ? Dicoms[CurrentSlice]
            : null;

        // A slice with no pixel grid is not displayable, and used to throw out of the property
        // setter that reached it. The rest of the study stays usable.
        if (slice is null || slice.Columns <= 0 || slice.Rows <= 0)
        {
            SliceImage = null;
            MaskImage = null;
            LocatorVisible = false;
            return;
        }

        SliceImage = AvaloniaBitmapConverter.ConvertToAvaloniaBitmap(slice, WindowWidth, WindowCenter);

        RenderMask();
        RenderLocator();
    }

    // A slice outside the analysed range is not a slice without a carotid, and neither is a slice
    // the sampling skipped, so each says which one it is.
    private void RenderMask()
    {
        if (!ShowMask)
        {
            MaskImage = null;
            MaskHint = string.Empty;
            return;
        }

        var mask = Analysis.MaskForSlice(CurrentSlice);
        if (mask is null)
        {
            MaskImage = null;
            MaskHint = Analysis.MissingMaskHint(CurrentSlice) ?? string.Empty;
            return;
        }

        try
        {
            MaskImage = AvaloniaBitmapConverter.DecodeMaskAsRedOutline(mask);
            MaskHint = string.Empty;
        }
        catch (Exception exception)
        {
            // This path runs on every slider move: an undecodable mask used to bring the whole
            // application down mid-examination. The measurements stay valid.
            MaskImage = null;
            MaskHint = string.Empty;
            Analysis.Status = $"Masque non affichable : {exception.Message}";
        }
    }

    private void RenderLocator()
    {
        if (SlicesCount <= 1)
        {
            LocatorVisible = false;
            return;
        }

        LocatorVisible = true;
        var position = SliceLocator.Compute(
            CurrentSlice, MinSlice, MaxSlice, SlicesCount, _indexIncreasesTowardHead);

        LocatorBandTop = position.RangeStartFromHead * LocatorHeight;
        LocatorBandHeight = Math.Max(1, (position.RangeEndFromHead * LocatorHeight) - LocatorBandTop);

        const double markerHeight = 3;
        LocatorMarkerTop = Math.Clamp(
            (position.MarkerFromHead * LocatorHeight) - (markerHeight / 2),
            0,
            LocatorHeight - markerHeight);
    }

    partial void OnCurrentSliceChanged(int value) => Render();

    partial void OnWindowWidthChanged(int value) => Render();

    partial void OnWindowCenterChanged(int value) => Render();

    partial void OnShowMaskChanged(bool value) => RenderMask();

    partial void OnMinSliceChanged(int value) => OnRangeChanged();

    partial void OnMaxSliceChanged(int value) => OnRangeChanged();

    // The range control used to move without ever reaching the analysis: the button is how the
    // user sends the range they actually want.
    private void OnRangeChanged()
    {
        RenderLocator();
        Analysis.RangeChanged = Analysis.RangeDiffersFrom(MinSlice, MaxSlice);
    }

    partial void OnSelectedWindowingOptionChanged(WindowingOption? value)
    {
        if (value is not null && Dicoms.Length > 0)
        {
            ApplyWindowingOption(value);
        }
    }

    partial void OnShowVolumeChanged(bool value)
    {
        if (value && Dicoms.Length > 0)
        {
            _ = Volume.BuildAsync(
                Dicoms,
                Math.Max(0, MinSlice - 1),
                Math.Min(Dicoms.Length - 1, MaxSlice - 1));
        }
    }

    [RelayCommand]
    private void ResetSelection()
    {
        if (Dicoms.Length == 0)
        {
            return;
        }

        SelectedWindowingOption = null;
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

    /// <summary>
    /// Cervical region, then segmentation and measurements -- none of it named in the UI.
    /// </summary>
    /// <param name="userAsked">
    /// True when the user explicitly asked to send: the only case where slices may leave for a
    /// non-local service.
    /// </param>
    public async Task AnalyzeAsync(CancellationToken cancellationToken, bool userAsked = false)
    {
        if (Dicoms.Length == 0)
        {
            return;
        }

        if (!userAsked && !StenosisApi.IsLoopback)
        {
            // docs/COMPLIANCE.md §4: sending slices without an explicit action is only
            // acceptable while the service stays on this machine.
            Analysis.Status = $"Le service ({StenosisApi.BaseUrl}) n'est pas sur cette machine : "
                            + "l'envoi des coupes demande votre accord.";
            Analysis.CanRetry = true;
            return;
        }

        try
        {
            Analysis.Status = "Localisation de la région cervicale…";
            int windowWidth = WindowWidth;
            int windowCenter = WindowCenter;

            // Off the UI thread: detection reads the pixels of half the series, and the slice
            // slider has to stay responsive meanwhile.
            var neck = await Task.Run(
                () => NeckDetectionService.DetectNeckAsync(
                    Dicoms, windowWidth, windowCenter, cancellationToken: cancellationToken),
                cancellationToken);

            ApplyNeckDetectionResult(neck);
            await Analysis.AnalyzeAsync(Dicoms, MinSlice, MaxSlice, cancellationToken);
            RenderMask();
        }
        catch (OperationCanceledException)
        {
            // Left the study or asked for a new pass: nothing to tell the user.
        }
        catch (Exception exception)
        {
            Analysis.Status = $"Échec de l'analyse : {exception.Message}";
            Analysis.CanRetry = true;
        }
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
}
