using System;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using DeepBridge.Desktop.Rendering;
using DeepBridge.Desktop.ViewModels;

namespace DeepBridge.Desktop.Views;

public partial class DicomViewer : Window
{
    // Constructeur sans parametre requis par le chargeur XAML d'Avalonia (previewer/hot reload).
    public DicomViewer()
    {
        InitializeComponent();
    }

    public DicomViewer(string folder) : this()
    {
        var ctx = new DicomViewerViewModel();
        ctx.LoadSeries(folder);
        DataContext = ctx;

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
        #endregion

        #region right
        WindowCenterSliderLabel.Text = $"Window Center : {ctx.WindowCenter}";
        WindowCenterSlider.Value = ctx.WindowCenter;

        WindowWidthSliderLabel.Text = $"Window Width : {ctx.WindowWidth}";
        WindowWidthSlider.Value = ctx.WindowWidth;
        #endregion
    }

    #region Events

    private void ResetSelection_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is DicomViewerViewModel ctx)
        {
            ctx.ResetSelection();
            ChangeSlice(ctx.CurrentSlice);
        }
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

    private async void Render3D_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not DicomViewerViewModel ctx || ctx.Dicoms.Length == 0)
        {
            return;
        }

        // Utilise le cadrage courant (par defaut la serie entiere, ou la plage cervicale
        // si "Localiser le cou" a deja ete lance) : evite d'envoyer des coupes hors sujet
        // (cf. DEEPBRIDGE_ARCHITECTURE_V2.md, D1) au nuage de points.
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
