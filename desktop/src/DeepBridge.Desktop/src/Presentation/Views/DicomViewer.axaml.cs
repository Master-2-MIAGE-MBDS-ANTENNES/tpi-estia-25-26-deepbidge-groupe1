using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using DeepBridge.Dicom.Neck;
using DeepBridge.Desktop.Infrastructure.Rendering;
using DeepBridge.Desktop.Infrastructure.Api;
using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Presentation.Views;

public partial class DicomViewer : Window
{
    private readonly string _folder = string.Empty;

    private StenosisAnalysisViewModel? _analysis;

    /// <summary>Covers the whole life of the window: reading the series, then analysing.</summary>
    private CancellationTokenSource? _work;

    // Parameterless constructor required by the Avalonia XAML loader.
    public DicomViewer()
    {
        InitializeComponent();
    }

    public DicomViewer(string folder) : this()
    {
        _folder = folder;
        var ctx = new DicomViewerViewModel();

        _analysis = new StenosisAnalysisViewModel(
            StenosisApi.Create(),
            slice => AvaloniaBitmapConverter.EncodePng(slice, ctx.WindowWidth, ctx.WindowCenter));

        // Set before the window's own context, otherwise the panel inherits the wrong type for
        // a moment and every compiled binding in it logs an error.
        AnalysisPanel.DataContext = _analysis;
        DataContext = ctx;
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _ = OpenStudyAsync();
    }

    // Closing the study cancels what is running: otherwise reading and analysis carry on for a
    // dead window, and opening another study leaves two inferences competing.
    protected override void OnClosed(EventArgs e)
    {
        _work?.Cancel();
        base.OnClosed(e);
    }

    private async Task OpenStudyAsync()
    {
        if (DataContext is not DicomViewerViewModel ctx)
        {
            return;
        }

        _work?.Cancel();
        _work = new CancellationTokenSource();
        var cancellationToken = _work.Token;

        try
        {
            await ctx.LoadSeriesAsync(_folder, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            ctx.LoadingStatus = $"Série illisible : {exception.Message}";
            ctx.IsLoading = true;
            return;
        }

        if (ctx.Dicoms.Length == 0)
        {
            ctx.LoadingStatus = "Aucune coupe lisible dans ce dossier.";
            ctx.IsLoading = true;
            return;
        }

        WindowOptimisationComboBox.ItemsSource = ctx.WindowingOptions;

        MinSlice.Minimum = 1;
        MinSlice.Maximum = ctx.Dicoms.Length;
        MaxSlice.Minimum = 1;
        MaxSlice.Maximum = ctx.Dicoms.Length;

        ChangeSlice(ctx.CurrentSlice);

        await RunAnalysisAsync(cancellationToken);
    }

    /// <summary>Cervical region, segmentation, measurements -- none of it named in the UI.</summary>
    /// <param name="userAsked">
    /// True when the user explicitly asked to send: the only case where slices may leave for a
    /// non-local service.
    /// </param>
    private async Task RunAnalysisAsync(CancellationToken cancellationToken, bool userAsked = false)
    {
        if (DataContext is not DicomViewerViewModel ctx || _analysis is null || ctx.Dicoms.Length == 0)
        {
            return;
        }

        if (!userAsked && !StenosisApi.IsLoopback)
        {
            // docs/COMPLIANCE.md §4: sending slices without an explicit action is only
            // acceptable while the service stays on this machine.
            _analysis.Status = $"Le service ({StenosisApi.BaseUrl}) n'est pas sur cette machine : "
                             + "l'envoi des coupes demande votre accord.";
            _analysis.CanRetry = true;
            return;
        }

        try
        {
            _analysis.Status = "Localisation de la région cervicale…";
            int windowWidth = ctx.WindowWidth;
            int windowCenter = ctx.WindowCenter;

            // Off the UI thread: detection reads the pixels of half the series, and the slice
            // slider has to stay responsive meanwhile.
            var neck = await Task.Run(
                () => NeckDetectionService.DetectNeckAsync(
                    ctx.Dicoms, windowWidth, windowCenter, cancellationToken: cancellationToken),
                cancellationToken);

            ctx.ApplyNeckDetectionResult(neck);
            ChangeSlice(ctx.CurrentSlice);

            _analysis.Symptomatic = SymptomaticCheck.IsChecked;
            await _analysis.AnalyzeAsync(ctx.Dicoms, ctx.MinSlice, ctx.MaxSlice, cancellationToken);
            UpdateMaskOverlay(ctx.CurrentSlice);
        }
        catch (OperationCanceledException)
        {
            // Window closed or a new pass requested: nothing to tell the user.
        }
        catch (Exception exception)
        {
            _analysis.Status = $"Échec de l'analyse : {exception.Message}";
            _analysis.CanRetry = true;
        }
    }

    private void ChangeSlice(int index)
    {
        if (DataContext is not DicomViewerViewModel ctx)
        {
            return;
        }

        ctx.CurrentSlice = index;
        var currentSlice = ctx.Dicoms[index];

        SliceRepresentation.Source = AvaloniaBitmapConverter.ConvertToAvaloniaBitmap(currentSlice, ctx.WindowWidth, ctx.WindowCenter);

        SliceInformation.Text = $"Slice {index} of {ctx.SlicesCount - 1}";
        SliceSlider.Minimum = 1;
        SliceSlider.Maximum = ctx.SlicesCount - 1;
        SliceSlider.Value = index;

        MinSlice.Value = ctx.MinSlice;
        MaxSlice.Value = ctx.MaxSlice;
        RangeHint.Text = $"{ctx.MaxSlice - ctx.MinSlice + 1} coupes sur {ctx.SlicesCount}";

        WindowCenterSliderLabel.Text = $"Window Center : {ctx.WindowCenter}";
        WindowCenterSlider.Value = ctx.WindowCenter;

        WindowWidthSliderLabel.Text = $"Window Width : {ctx.WindowWidth}";
        WindowWidthSlider.Value = ctx.WindowWidth;

        UpdateMaskOverlay(index);
        UpdateSliceLocator(ctx);
    }

    // Must stay aligned with the Height="140" set in DicomViewer.axaml: read from the XAML
    // rather than Bounds.Height, which is 0 before the first layout pass.
    private const double SliceLocatorHeight = 140;

    private void UpdateSliceLocator(DicomViewerViewModel ctx)
    {
        if (ctx.SlicesCount <= 1)
        {
            SliceLocatorWidget.IsVisible = false;
            return;
        }

        SliceLocatorWidget.IsVisible = true;
        SliceLocatorOrientationLabel.Text = ctx.OrientationLabel;

        var position = ctx.GetSlicePosition();

        double bandTop = position.RangeStartFromHead * SliceLocatorHeight;
        double bandBottom = position.RangeEndFromHead * SliceLocatorHeight;
        Canvas.SetTop(SliceLocatorRangeBand, bandTop);
        SliceLocatorRangeBand.Height = Math.Max(1, bandBottom - bandTop);

        const double markerHeight = 3;
        double markerTop = Math.Clamp(
            (position.MarkerFromHead * SliceLocatorHeight) - (markerHeight / 2),
            0,
            SliceLocatorHeight - markerHeight);
        Canvas.SetTop(SliceLocatorMarker, markerTop);
    }

    // A slice outside the analysed range is not a slice without a carotid, so it says so
    // rather than showing nothing.
    private void UpdateMaskOverlay(int index)
    {
        var mask = _analysis?.MaskForSlice(index);
        if (mask is null)
        {
            MaskOverlay.Source = null;
            MaskOverlay.IsVisible = false;
            OutOfRangeHint.IsVisible = _analysis?.HasResult == true;
            return;
        }

        try
        {
            MaskOverlay.Source = AvaloniaBitmapConverter.DecodeMaskAsRedOutline(mask);
            MaskOverlay.IsVisible = true;
        }
        catch (Exception exception)
        {
            // This path runs on every slider move: an undecodable mask used to bring the whole
            // application down mid-examination. The measurements stay valid.
            MaskOverlay.Source = null;
            MaskOverlay.IsVisible = false;
            if (_analysis is not null)
            {
                _analysis.Status = $"Masque non affichable : {exception.Message}";
            }
        }

        OutOfRangeHint.IsVisible = false;
    }

    #region Events

    private void ResetSelection_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is DicomViewerViewModel ctx)
        {
            ctx.ResetSelection();
            WindowOptimisationComboBox.SelectedItem = null;
            ChangeSlice(ctx.CurrentSlice);
        }
    }

    private void SliceRange_ValueChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (DataContext is not DicomViewerViewModel ctx || ctx.Dicoms.Length == 0)
        {
            return;
        }

        int min = (int)(MinSlice.Value ?? 1);
        int max = (int)(MaxSlice.Value ?? ctx.Dicoms.Length);
        if (min == ctx.MinSlice && max == ctx.MaxSlice)
        {
            return; // Echo of ChangeSlice writing the bounds: no loop.
        }

        ctx.MinSlice = Math.Clamp(min, 1, ctx.Dicoms.Length);
        ctx.MaxSlice = Math.Clamp(max, ctx.MinSlice, ctx.Dicoms.Length);
        ChangeSlice(ctx.CurrentSlice);
    }

    // Only appears after a failure, or when the service is not local and awaits consent.
    private async void Retry_Click(object? sender, RoutedEventArgs e)
    {
        _work?.Cancel();
        _work = new CancellationTokenSource();
        await RunAnalysisAsync(_work.Token, userAsked: true);
    }

    private async void Render3D_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not DicomViewerViewModel ctx || ctx.Dicoms.Length == 0)
        {
            return;
        }

        int minSlice = Math.Max(0, ctx.MinSlice - 1);
        int maxSlice = Math.Min(ctx.Dicoms.Length - 1, ctx.MaxSlice - 1);

        var window = new Volume3DWindow(ctx.Dicoms, minSlice, maxSlice);
        await window.ShowDialog<bool>(this);
    }

    private void SliceSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        double newValue = e.NewValue;
        ChangeSlice((int)newValue);
    }

    private void WindowCenterSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (DataContext is DicomViewerViewModel ctx)
        {
            ctx.WindowCenter = (int)e.NewValue;
            ChangeSlice(ctx.CurrentSlice);
        }
    }

    private void WindowWidthSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (DataContext is DicomViewerViewModel ctx)
        {
            ctx.WindowWidth = (int)e.NewValue;
            ChangeSlice(ctx.CurrentSlice);
        }
    }

    private void WindowOptimisationComboBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox combo || DataContext is not DicomViewerViewModel ctx)
        {
            return;
        }

        if (combo.SelectedItem is WindowingOption option)
        {
            ctx.ApplyWindowingOption(option);
            ChangeSlice(ctx.CurrentSlice);
        }
    }
    #endregion
}
