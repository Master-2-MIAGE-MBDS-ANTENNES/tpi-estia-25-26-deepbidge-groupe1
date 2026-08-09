using System;
using Avalonia.Controls;
using DeepBridge.Dicom.Domain.Models;
using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Presentation.Views;

public partial class NeckDetectionDialog : Window
{
    private DicomMetadata[] _dicoms = [];
    private int _windowWidthValue;
    private int _windowCenterValue;

    public NeckDetectionResult? Result => ((NeckDetectionDialogViewModel)DataContext!).Result;

    // Parameterless constructor required by the Avalonia XAML loader.
    public NeckDetectionDialog()
    {
        InitializeComponent();
        DataContext = new NeckDetectionDialogViewModel();
    }

    public NeckDetectionDialog(DicomMetadata[] dicoms, int windowWidthValue, int windowCenterValue) : this()
    {
        _dicoms = dicoms;
        _windowWidthValue = windowWidthValue;
        _windowCenterValue = windowCenterValue;

        var ctx = (NeckDetectionDialogViewModel)DataContext!;
        ctx.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(NeckDetectionDialogViewModel.ProgressValue):
                    ProgressBar.Value = ctx.ProgressValue;
                    break;
                case nameof(NeckDetectionDialogViewModel.StatusText):
                    ProgressText.Text = ctx.StatusText;
                    break;
                case nameof(NeckDetectionDialogViewModel.CanCancel):
                    CancelButton.IsEnabled = ctx.CanCancel;
                    break;
            }
        };

        CancelButton.Click += (_, _) => ctx.CancelCommand.Execute(null);

        Opened += async (_, _) =>
            await ctx.StartDetectionAsync(_dicoms, _windowWidthValue, _windowCenterValue, success => Close(success));
    }
}
