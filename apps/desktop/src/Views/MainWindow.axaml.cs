using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DeepBridge.DicomCore.Models;
using DeepBridge.Desktop.ViewModels;

namespace DeepBridge.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainWindowViewModel();
    }

    #region Events
    private async void BrowseButton_Click(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions()
        {
            Title = "Select DICOM folder",
            AllowMultiple = false
        });

        if (folders.Count > 0 && DataContext is MainWindowViewModel ctx)
        {
            var folder = folders[0];
            ctx.DefaultDirectory = folder.Path.LocalPath;
            ctx.LoadFolders(folder.Path.LocalPath);
        }
    }

    private void DataGrid_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not DataGrid dataGrid)
        {
            return;
        }

        if (dataGrid.SelectedItem is DicomItem item && DataContext is MainWindowViewModel ctx)
        {
            ctx.SelectFolder(item);
        }
    }

    private async void ViewDicomButton_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel ctx)
        {
            var viewer = new DicomViewer(ctx.SelectedFolder);
            await viewer.ShowDialog<bool>(this);
        }
    }
    #endregion Events
}
