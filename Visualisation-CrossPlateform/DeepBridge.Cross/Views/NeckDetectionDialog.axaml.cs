using Avalonia.Controls;
using Avalonia.Interactivity;
using System;
using System.Threading;
using System.Threading.Tasks;
using DeepBridge.Core.Models;
using DeepBridge.Core.Services;

namespace DeepBridge.Cross.Views;

public partial class NeckDetectionDialog : Window
{
    private readonly DicomMetadata[] _dicoms;
    private readonly int _windowWidthValue;
    private readonly int _windowCenterValue;
    private CancellationTokenSource _cts = new();

    public NeckDetectionResult? Result { get; private set; }

    public NeckDetectionDialog(DicomMetadata[] dicoms, int windowWidthValue, int windowCenterValue)
    {
        InitializeComponent();
        _dicoms = dicoms;
        _windowWidthValue = windowWidthValue;
        _windowCenterValue = windowCenterValue;

        CancelButton.Click += (_, _) => _cts.Cancel();

        Opened += async (_, _) => await StartDetectionAsync();
    }

    public async Task StartDetectionAsync()
    {
        try
        {
            var progress = new Progress<(int current, int total)>(p =>
            {
                double percent = (double)p.current / p.total * 100;
                ProgressBar.Value = percent;
                ProgressText.Text = $"Analyse des coupes... {percent:F1}%";
            });

            Result = await NeckDetectionService.DetectNeckAsync(_dicoms, _windowWidthValue, _windowCenterValue, progress);

            Close(true);
        }
        catch (OperationCanceledException)
        {
            Result = null;
            Close(false);
        }
        catch (Exception ex)
        {
            // await MessageBox.Avalonia.MessageBoxManager
            //     .GetMessageBoxStandardWindow("Erreur", $"Erreur pendant la détection : {ex.Message}")
            //     .Show();
            Close(false);
        }
    }
}