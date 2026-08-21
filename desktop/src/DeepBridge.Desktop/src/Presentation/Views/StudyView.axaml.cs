using Avalonia.Controls;
using DeepBridge.Desktop.Infrastructure.Rendering;
using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Presentation.Views;

public partial class StudyView : UserControl
{
    public StudyView()
    {
        InitializeComponent();
        CutLineOverlay.LineCompleted += OnCutLineCompleted;
    }

    private async void OnCutLineCompleted(object? sender, CutLineCompletedEventArgs e)
    {
        if (DataContext is DicomViewerViewModel viewModel)
        {
            await viewModel.ApplyCutLineAsync(e.Start.X, e.Start.Y, e.End.X, e.End.Y);
        }
    }
}
