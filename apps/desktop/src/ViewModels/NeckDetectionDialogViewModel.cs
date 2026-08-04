using System;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeepBridge.DicomCore.Models;
using DeepBridge.DicomCore.Neck;

namespace DeepBridge.Desktop.ViewModels;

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

    // onFinished(true) : analyse reussie, Result exploitable. onFinished(false) : annulee.
    // Erreur inattendue : ne ferme pas le dialogue, affiche le message pour que l'utilisateur
    // comprenne l'echec (comportement d'origine de ce ViewModel).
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
            Result = await NeckDetectionService.DetectNeckAsync(dicoms, windowWidth, windowCenter, progress, _cts.Token);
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
