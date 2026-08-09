using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DeepBridge.Dicom.Domain.Models;
using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Presentation.Views;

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
        if (DataContext is not MainWindowViewModel ctx)
        {
            return;
        }

        DicomViewer viewer;
        try
        {
            viewer = new DicomViewer(ctx.SelectedFolder);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException)
        {
            // Séries mélangées ou dossier illisible : le dire, plutôt que fermer l'application.
            ctx.FolderHint = $"Série inexploitable : {exception.Message}";
            return;
        }

        await viewer.ShowDialog<bool>(this);
    }
    #endregion Events
}
