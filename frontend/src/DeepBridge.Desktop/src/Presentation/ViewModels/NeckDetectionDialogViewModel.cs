using System;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeepBridge.Dicom.Domain.Models;
using DeepBridge.Dicom.Domain.Neck;

namespace DeepBridge.Desktop.Presentation.ViewModels;

public partial class NeckDetectionDialogViewModel : ObservableObject
{
    [ObservableProperty]
    private double _progressValue;

    [ObservableProperty]
    private string _statusText = "Analyse en cours...";

    [ObservableProperty]
    private bool _canCancel = true;

    public NeckDetectionResult? Result { get; private set; }

    private CancellationTokenSource? _cts;

    [RelayCommand]
    private void Cancel() => _cts?.Cancel();

    // onFinished(true): Result is usable. onFinished(false): cancelled.
    // On unexpected error the dialog stays open and shows the message.
    public async Task StartDetectionAsync(DicomMetadata[] dicoms, int windowWidth, int windowCenter, Action<bool> onFinished)
    {
        _cts = new CancellationTokenSource();

        var progress = new Progress<(int current, int total)>(p =>
        {
            ProgressValue = (double)p.current / p.total * 100;
            StatusText = $"Analyse {p.current}/{p.total}...";
        });

        try
        {
            Result = await NeckDetectionService.DetectNeckAsync(
                dicoms, windowWidth, windowCenter, progress: progress, cancellationToken: _cts.Token);
            StatusText = "Analyse terminée";
            CanCancel = false;
            onFinished(true);
        }
        catch (OperationCanceledException)
        {
            Result = null;
            StatusText = "Analyse annulée.";
            CanCancel = false;
            onFinished(false);
        }
        catch (Exception ex)
        {
            StatusText = $"Erreur : {ex.Message}";
            CanCancel = false;
        }
    }
}
