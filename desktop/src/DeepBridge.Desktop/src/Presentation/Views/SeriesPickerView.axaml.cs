using Avalonia.Controls;
using Avalonia.Input;
using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Presentation.Views;

public partial class SeriesPickerView : UserControl
{
    public SeriesPickerView() => InitializeComponent();

    // A click already previews the row; a double-click is the fast path straight to opening it,
    // same as the button below. Lost when this view was rewritten into a sidebar, now restored.
    private void OnSeriesDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.OpenSelectedCommand.Execute(null);
        }
    }
}
