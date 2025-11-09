using System;
using System.Threading.Tasks;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Input;
using DeepBridge.Core.Models;
using DeepBridge.Core.Services;

namespace DeepBridge.Cross.ViewModels;

public class NeckDetectionDialogViewModel : INotifyPropertyChanged
{
    private double _progressValue;
    public double ProgressValue
    {
        get => _progressValue;
        set { _progressValue = value; OnPropertyChanged(); }
    }

    private string _statusText = "Analyse en cours...";
    public string StatusText
    {
        get => _statusText;
        set { _statusText = value; OnPropertyChanged(); }
    }

    private bool _canCancel = true;
    public bool CanCancel
    {
        get => _canCancel;
        set { _canCancel = value; OnPropertyChanged(); }
    }

    public NeckDetectionResult? Result { get; private set; }
    public ICommand CancelCommand { get; }

    private CancellationTokenSource? _cts;

    public NeckDetectionDialogViewModel()
    {
        CancelCommand = new RelayCommand(_ => _cts?.Cancel(), _ => CanCancel);
    }

    public async void StartDetection(DicomMetadata[] dicoms, int ww, int wc, Action closeAction)
    {
        _cts = new CancellationTokenSource();

        var progress = new Progress<(int current, int total)>(p =>
        {
            ProgressValue = (double)p.current / p.total * 100;
            StatusText = $"Analyse {p.current}/{p.total}...";
        });

        try
        {
            var result = await NeckDetectionService.DetectNeckAsync(dicoms, ww, wc, progress);
            Result = result;
            StatusText = "Analyse terminée ✅";
            CanCancel = false;
            await Task.Delay(500);
            closeAction();
        }
        catch (OperationCanceledException)
        {
            StatusText = "Analyse annulée.";
            CanCancel = false;
            await Task.Delay(500);
            closeAction();
        }
        catch (Exception ex)
        {
            StatusText = $"Erreur : {ex.Message}";
            CanCancel = false;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? n = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

public class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, bool>? _canExecute;
    public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }
    public bool CanExecute(object? p) => _canExecute?.Invoke(p) ?? true;
    public void Execute(object? p) => _execute(p);
    public event EventHandler? CanExecuteChanged;
}