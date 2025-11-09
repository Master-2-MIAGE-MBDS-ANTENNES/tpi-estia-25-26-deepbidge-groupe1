using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using DeepBridge.Core.Models;
using DeepBridge.Core.Services;
using DeepBridge.Cross.Utils;
using DeepBridge.Cross.ViewModels;
using DeepBridge.Cross.Views;

namespace DeepBridge.Cross;

public partial class DicomViewer : Window
{
    private DicomMetadata[] Dicoms;

    private string DefaultWindowOptimisationLabel = "--Par default";

    private string AutomatiqueWindowOptimisationLabel = "Automatique";
    
    public DicomViewer(string folder)
    {
        InitializeComponent();
        // var folder ="/Users/Lekazuz/Dev/Bossy/M2/innovation/datasets/scan/SF103E8_10.241.3.232_20210118173228207_CT_SR/SF103E8_10.241.3.232_20210118173228207/1.2.840.113619.2.5.1695209168.18201616.170927175643.601";

        Dicoms = DicomService.ReadAllDicomFiles(folder);
        
        var ctx = new DicomViewerViewModel();
        ctx.CurrentSlice = 0;
        ctx.SlicesCount = Dicoms.Length;
        ctx.WindowCenter = Dicoms.Length > 0 ? Dicoms[0].WindowCenter : 0;
        ctx.WindowWidth = Dicoms.Length > 0 ? Dicoms[0].WindowWidth : 0;
        ctx.MinSlice = 1;
        ctx.MaxSlice = Dicoms.Length;

        DataContext = ctx;
        var options = WindowOptimisationService.Presets.Select(it => it.Label).ToList();
        options.Insert(0, DefaultWindowOptimisationLabel);
        options.Insert(options.Count , AutomatiqueWindowOptimisationLabel);
        WindowOptimisationComboBox.ItemsSource = options;

        MinSlice.Minimum = 1;
        MinSlice.Maximum = Dicoms.Length;
        MaxSlice.Minimum = 1;
        MaxSlice.Minimum = Dicoms.Length;
        
        ChangeSlice(ctx.CurrentSlice);
    }

    private void ChangeSlice(int index)
    {
        if (DataContext is DicomViewerViewModel ctx)
        {
            ctx.CurrentSlice = index;
            var currentSlice = Dicoms[index];
        
            #region left
            PatientIdInfo.Text = currentSlice.PatientID;
            PatientNameInfo.Text = currentSlice.PatientName;
            PatientSexInfo.Text = currentSlice.PatientName;
            ModalityInfo.Text = currentSlice.Modality;
            ResolutionInfo.Text = currentSlice.Rows + " x " + currentSlice.Columns;

            SliceRepresentation.Source = ImagesUtil.ConvertToAvaloniaBitmap(currentSlice, ctx.WindowWidth, ctx.WindowCenter);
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
    } 
    
    #region Events

    private void ResetSelection_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is DicomViewerViewModel ctx)
        {
            ctx.MinSlice = 1;
            ctx.MaxSlice = Dicoms.Length;
            ctx.WindowCenter = Dicoms[ctx.CurrentSlice].WindowCenter;
            ctx.WindowWidth = Dicoms[ctx.CurrentSlice].WindowWidth;
            ChangeSlice(ctx.CurrentSlice);
        }
    }
    private async void NeckDetect_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var dialog = new NeckDetectionDialog(Dicoms, -1, -1);

        var result = await dialog.ShowDialog<bool>(this);
        
        if (result && dialog.Result != null && DataContext is DicomViewerViewModel ctx)
        {
            var r = dialog.Result;
            ctx.CurrentSlice = r.BestSlice;
            ctx.MinSlice = r.NeckTop;
            ctx.MaxSlice = r.NeckBottom;
            ChangeSlice(ctx.CurrentSlice);
        }
    }
    
    private void SliceSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        double newValue = e.NewValue;
        ChangeSlice((int) newValue);
    }
    
    private void WindowCenterSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (DataContext is DicomViewerViewModel ctx)
        {
            ctx.WindowCenter = (int) e.NewValue;
            ChangeSlice(ctx.CurrentSlice);
        }
    }
    
    private void WindowWidthSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (DataContext is DicomViewerViewModel ctx)
        {
            ctx.WindowWidth = (int) e.NewValue;
            ChangeSlice(ctx.CurrentSlice);
        }
    }
    
    private void WindowOptimisationComboBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox combo && DataContext is DicomViewerViewModel ctx)
        {
            var selected = combo.SelectedItem;
            if (selected == DefaultWindowOptimisationLabel)
            {
                ctx.WindowWidth = Dicoms[ctx.CurrentSlice].WindowWidth;
                ctx.WindowCenter = Dicoms[ctx.CurrentSlice].WindowCenter;
            }
            else if (selected == AutomatiqueWindowOptimisationLabel)
            {
                OptimisationPreset preset = WindowOptimisationService.GetPresetForAutomaticOptimisation(Dicoms[ctx.CurrentSlice]);
                ctx.WindowWidth = preset.Width;
                ctx.WindowCenter = preset.Center;
            }
            else
            {
                OptimisationPreset preset = WindowOptimisationService.GetPresetByLabel(selected.ToString());
                ctx.WindowWidth = preset.Width;
                ctx.WindowCenter = preset.Center;
            }
            ChangeSlice(ctx.CurrentSlice);
        }
    }
    #endregion
}