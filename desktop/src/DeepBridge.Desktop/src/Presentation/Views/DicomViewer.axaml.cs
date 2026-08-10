using System;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using DeepBridge.Desktop.Infrastructure.Rendering;
using DeepBridge.Desktop.Infrastructure.Api;
using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Presentation.Views;

public partial class DicomViewer : Window
{
    private StenosisAnalysisViewModel? _analysis;

    // Parameterless constructor required by the Avalonia XAML loader.
    public DicomViewer()
    {
        InitializeComponent();
    }

    public DicomViewer(string folder) : this()
    {
        var ctx = new DicomViewerViewModel();
        ctx.LoadSeries(folder);
        DataContext = ctx;

        // Les coupes partent vers l'API telles qu'elles sont affichées : même fenêtrage.
        _analysis = new StenosisAnalysisViewModel(
            StenosisApi.Create(),
            slice => AvaloniaBitmapConverter.EncodePng(slice, ctx.WindowWidth, ctx.WindowCenter));

        WindowOptimisationComboBox.ItemsSource = ctx.WindowingOptions;

        MinSlice.Minimum = 1;
        MinSlice.Maximum = ctx.Dicoms.Length;
        MaxSlice.Minimum = 1;
        MaxSlice.Maximum = ctx.Dicoms.Length;

        ChangeSlice(ctx.CurrentSlice);
    }

    private void ChangeSlice(int index)
    {
        if (DataContext is not DicomViewerViewModel ctx)
        {
            return;
        }

        ctx.CurrentSlice = index;
        var currentSlice = ctx.Dicoms[index];

        #region left
        PatientIdInfo.Text = currentSlice.PatientID;
        PatientNameInfo.Text = currentSlice.PatientName;
        PatientSexInfo.Text = currentSlice.PatientSex;
        ModalityInfo.Text = currentSlice.Modality;
        ResolutionInfo.Text = currentSlice.Rows + " x " + currentSlice.Columns;

        SliceRepresentation.Source = AvaloniaBitmapConverter.ConvertToAvaloniaBitmap(currentSlice, ctx.WindowWidth, ctx.WindowCenter);
        #endregion

        #region center
        SliceInformation.Text = $"Slice {index} of {ctx.SlicesCount - 1}";
        SliceSlider.Minimum = 1;
        SliceSlider.Maximum = ctx.SlicesCount - 1;
        SliceSlider.Value = index;

        MinSlice.Value = ctx.MinSlice;
        MaxSlice.Value = ctx.MaxSlice;
        RangeHint.Text = $"{ctx.MaxSlice - ctx.MinSlice + 1} coupes sur {ctx.SlicesCount}";
        #endregion

        #region right
        WindowCenterSliderLabel.Text = $"Window Center : {ctx.WindowCenter}";
        WindowCenterSlider.Value = ctx.WindowCenter;

        WindowWidthSliderLabel.Text = $"Window Width : {ctx.WindowWidth}";
        WindowWidthSlider.Value = ctx.WindowWidth;

        UpdateMaskOverlay(index);
        #endregion
    }

    // Le masque n'existe que pour les coupes envoyées à l'API : ailleurs, rien à superposer.
    private void UpdateMaskOverlay(int index)
    {
        var mask = _analysis?.MaskForSlice(index);
        MaskOverlay.Source = mask is null ? null : AvaloniaBitmapConverter.DecodePng(mask);
        MaskOverlay.IsVisible = mask is not null;
    }

    private void ShowAnalysis()
    {
        if (_analysis is null)
        {
            return;
        }

        AnalysisStatus.Text = _analysis.Status;
        LeftMeasurementInfo.Text = _analysis.LeftMeasurement;
        RightMeasurementInfo.Text = _analysis.RightMeasurement;
        LeftRecommendationInfo.Text = _analysis.LeftRecommendation;
        RightRecommendationInfo.Text = _analysis.RightRecommendation;
        AnalysisWarnings.Text = _analysis.Warnings;
        AnalysisMethod.Text = _analysis.Method.Length > 0 ? $"Méthode : {_analysis.Method}" : string.Empty;
        AnalysisDisclaimer.Text = _analysis.Disclaimer;
    }

    #region Events

    private void ResetSelection_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is DicomViewerViewModel ctx)
        {
            ctx.ResetSelection();
            // Sinon la liste continue d'afficher le préréglage qui vient d'être annulé.
            WindowOptimisationComboBox.SelectedItem = null;
            ChangeSlice(ctx.CurrentSlice);
        }
    }

    // Les deux bornes n'étaient reliées à rien : les modifier n'avait aucun effet sur la plage
    // réellement envoyée à l'analyse et à la vue 3D.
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
            return; // Écho de ChangeSlice qui vient d'écrire les bornes : pas de boucle.
        }

        ctx.MinSlice = Math.Clamp(min, 1, ctx.Dicoms.Length);
        ctx.MaxSlice = Math.Clamp(max, ctx.MinSlice, ctx.Dicoms.Length);
        ChangeSlice(ctx.CurrentSlice);
    }

    private async void NeckDetect_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not DicomViewerViewModel ctx)
        {
            return;
        }

        var dialog = new NeckDetectionDialog(ctx.Dicoms, -1, -1);
        var result = await dialog.ShowDialog<bool>(this);

        if (result && dialog.Result is not null)
        {
            ctx.ApplyNeckDetectionResult(dialog.Result);
            ChangeSlice(ctx.CurrentSlice);
        }
    }

    private async void AnalyzeStenosis_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not DicomViewerViewModel ctx || _analysis is null)
        {
            return;
        }

        _analysis.Symptomatic = SymptomaticCheck.IsChecked;
        AnalyzeButton.IsEnabled = false;
        AnalysisStatus.Text = $"Analyse des coupes {ctx.MinSlice} à {ctx.MaxSlice} en cours…";
        try
        {
            await _analysis.AnalyzeAsync(ctx.Dicoms, ctx.MinSlice, ctx.MaxSlice);
        }
        catch (Exception exception)
        {
            // Le ViewModel traite les erreurs du service ; il reste l'encodage des coupes.
            // Sans ce filet, un handler `async void` ferait tomber l'application.
            AnalysisStatus.Text = $"Échec de l'analyse : {exception.Message}";
            return;
        }
        finally
        {
            AnalyzeButton.IsEnabled = true;
        }

        ShowAnalysis();
        UpdateMaskOverlay(ctx.CurrentSlice);
    }

    private async void Render3D_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not DicomViewerViewModel ctx || ctx.Dicoms.Length == 0)
        {
            return;
        }

        // Use the current slice range, narrowed to the neck if it was located.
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
