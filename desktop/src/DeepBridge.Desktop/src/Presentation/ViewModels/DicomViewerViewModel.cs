using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeepBridge.Dicom.Imaging;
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
    private int _slicePaletteIndex;

    [ObservableProperty]
    private bool _isDrawingCutLine;

    public IReadOnlyList<string> SlicePaletteOptions { get; } =
        ["Niveaux de gris", "Niveaux inverses", "Fer chaud"];

    public double ImageAspectRatio =>
        Dicoms.Length > 0 && CurrentSlice >= 0 && CurrentSlice < Dicoms.Length && Dicoms[CurrentSlice].Rows > 0
            ? (double)Dicoms[CurrentSlice].Columns / Dicoms[CurrentSlice].Rows
            : 1.0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSlice))]
    private bool _showVolume;

    /// <summary>Null means the user has not picked a preset, which is not the same as "Default".</summary>
    [ObservableProperty]
    private WindowingOption? _selectedWindowingOption;

    public bool ShowSlice => !ShowVolume;

    public int SliceMaximum => Math.Max(1, SlicesCount - 1);

    // CurrentSlice stays the 0-based index Render() uses to address Dicoms[]; only the label
    // shown to the user is 1-based, to match SlicesCount everywhere else on screen (patient
    // card, range hint). Showing the raw 0-based index here used to make the same series report
    // two different totals depending which panel you read.
    public string SliceLabel => $"Coupe {CurrentSlice + 1} sur {SlicesCount}";

    public string RangeHint => $"{MaxSlice - MinSlice + 1} coupes sur {SlicesCount}";

    public string WindowCenterLabel => $"Centre : {WindowCenter} HU";

    public string WindowWidthLabel => $"Largeur : {WindowWidth} HU";

    public StenosisAnalysisViewModel Analysis { get; }

    public Volume3DViewModel Volume { get; } = new();

    public DicomMetadata[] Dicoms { get; private set; } = [];

    // A plain auto-property here never told the ComboBox anything changed: Initialize() filled
    // it well after the view had already bound to the empty list from the field initializer, and
    // nothing raised PropertyChanged to make it look again. The dropdown looked permanently empty.
    [ObservableProperty]
    private IReadOnlyList<WindowingOption> _windowingOptions = [];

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

        var options = new List<WindowingOption> { new("Par défaut (valeurs du fichier)", WindowingOptionKind.Default) };
        options.AddRange(WindowingPresetService.Presets.Select(p => new WindowingOption(p.Label, WindowingOptionKind.Preset, p)));
        options.Add(new WindowingOption("Automatique", WindowingOptionKind.Automatic));
        WindowingOptions = options;

        // The series opened here is always cervical (that is what this app reads): defaulting to
        // a soft-tissue window and making the user hunt for the carotid preset in a dropdown
        // served nobody. Still overridable from the same dropdown afterwards.
        SelectedWindowingOption = options.FirstOrDefault(option =>
            option.Kind == WindowingOptionKind.Preset
            && option.Preset?.Label == WindowingPresetService.CarotidPresetLabel);

        _initializing = false;
        Render();
    }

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
            return;
        }

        SliceImage = AvaloniaBitmapConverter.ConvertToAvaloniaBitmap(
            slice, WindowWidth, WindowCenter, (SlicePalette)Math.Clamp(SlicePaletteIndex, 0, 2));
        OnPropertyChanged(nameof(ImageAspectRatio));

        RenderMask();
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

    partial void OnCurrentSliceChanged(int value) => Render();

    partial void OnWindowWidthChanged(int value) => Render();

    partial void OnWindowCenterChanged(int value) => Render();

    partial void OnShowMaskChanged(bool value) => RenderMask();

    partial void OnSlicePaletteIndexChanged(int value) => Render();

    partial void OnMinSliceChanged(int value) => OnRangeChanged();

    partial void OnMaxSliceChanged(int value) => OnRangeChanged();

    // The range control used to move without ever reaching the analysis: the button is how the
    // user sends the range they actually want.
    private void OnRangeChanged()
    {
        Analysis.RangeChanged = Analysis.RangeDiffersFrom(MinSlice, MaxSlice);
        if (Dicoms.Length > 0)
        {
            Volume.UpdateAnalysisRange(Dicoms.Length, MinSlice, MaxSlice);
        }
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
            Volume.InitializeRange(Dicoms.Length, MinSlice, MaxSlice);
            if (Volume.PointCloud is null)
            {
                _ = BuildVolumeAsync();
            }
        }
        else if (!value)
        {
            // Back on 2D: drop the plane instead of leaving its trace stuck on the slice with no
            // way to clear it. The next "Définir un plan de coupe 3D" draws a fresh one anyway.
            Volume.PlaneEnabled = false;
        }
    }

    private IReadOnlyList<DeepBridge.Dicom.Volume.VolumeMask> DecodeVolumeMasks() =>
        Analysis.Masks.Select((png, index) =>
            AvaloniaBitmapConverter.DecodeVolumeMask(
                png, Analysis.FirstSliceIndex + (index * Analysis.Stride))).ToArray();

    private Task BuildVolumeAsync(CancellationToken cancellationToken = default) =>
        Volume.BuildAsync(Dicoms, DecodeVolumeMasks(), cancellationToken);

    [RelayCommand]
    private void DefineCutLine()
    {
        if (Dicoms.Length == 0) return;
        Volume.InitializeRange(Dicoms.Length, MinSlice, MaxSlice);

        // Le dessin doit être disponible immédiatement. Construire un volume cervical peut prendre
        // plusieurs secondes ; attendre ici donnait l’impression que le bouton ne fonctionnait pas
        // et empêchait le calque transparent de recevoir les événements. La construction est
        // reportée dans ApplyCutLineAsync, une fois la ligne terminée.
        IsDrawingCutLine = true;
    }

    public async Task ApplyCutLineAsync(double startX, double startY, double endX, double endY)
    {
        if (Dicoms.Length == 0) return;
        if (Volume.PointCloud is null) await BuildVolumeAsync();
        bool applied = Volume.ApplyCutLine(
            Dicoms[CurrentSlice], CurrentSlice, Dicoms.Length,
            new Vector2((float)startX, (float)startY),
            new Vector2((float)endX, (float)endY));
        IsDrawingCutLine = false;
        if (applied) ShowVolume = true;
    }

    // Sets an explicit target rather than letting the 2D/3D buttons toggle their own state: a
    // plain two-way IsChecked binding on paired ToggleButtons let clicking the already-active one
    // flip it off before the paired negated binding caught up, occasionally leaving neither
    // looking selected. Setting the same value again here is just a no-op.
    [RelayCommand]
    private void SetShowVolume(bool value) => ShowVolume = value;

    [RelayCommand]
    private void ResetSelection()
    {
        if (Dicoms.Length == 0)
        {
            return;
        }

        SelectedWindowingOption = null;
        SlicePaletteIndex = 0;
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
        // NeckDetectionResult indices are 0-based (they address Dicoms[] directly), but
        // MinSlice/MaxSlice are 1-based everywhere else in this view model (see AnalyzeAsync).
        CurrentSlice = result.BestSlice;
        MinSlice = result.NeckTop + 1;
        MaxSlice = result.NeckBottom + 1;
        Volume.InitializeRange(Dicoms.Length, MinSlice, MaxSlice);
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
            // Sending slices without an explicit action is only acceptable while the service
            // stays on this machine.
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
            if (Volume.PointCloud is not null)
            {
                await BuildVolumeAsync(cancellationToken);
            }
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

}
