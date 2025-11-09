using Avalonia.Controls;
using Avalonia.Interactivity;
using System.Collections.ObjectModel;
using System.IO;
using Avalonia.Platform.Storage;
using DeepBridge.Core.Models;
using DeepBridge.Core.Services;
using DeepBridge.Cross.Utils;
using DeepBridge.Cross.ViewModels;

namespace DeepBridge.Cross;

public partial class MainWindow : Window
{

    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainWindowViewModel();
        // tmp
        // var folder ="/Users/Lekazuz/Dev/Bossy/M2/innovation/datasets/scan/SF103E8_10.241.3.232_20210118173228207_CT_SR/SF103E8_10.241.3.232_20210118173228207";
        // DirectoryTextBox.Text = folder;
        // LoadDirectory(folder);
    }

    #region Events
    private async void BrowseButton_Click(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions()
        {
            Title = "Select DICOM folder",
            AllowMultiple = false
        });

        if (folders.Count > 0)
        {
            var folder = folders[0];
            DirectoryTextBox.Text = folder.Path.LocalPath;
            LoadDirectory(folder.Path.LocalPath);
        }
    }

    private void DataGrid_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        var dataGrid = (DataGrid)sender;
        if (dataGrid.SelectedItem is DicomItem item && DataContext is MainWindowViewModel ctx)
        {
            DicomFolderSummary summary = DicomService.GetFolderSummary(item.Path);
            PathInfo.Text = summary.Path;
            DicomFilesCountInfo.Text = $"{summary.DicomFilesCount} MB";
            FolderSizeInfo.Text = $"{summary.FolderSizeMB}";
            PatientIdInfo.Text = $"Patient Id : {summary.PatientID}";
            PatientNameInfo.Text = $"Patient Name : {summary.PatientName}";
            PatientSexInfo.Text = $"Patient Sexe : {summary.PatientName}";
            ModalityInfo.Text = summary.Modality;
            ResolutionInfo.Text = summary.Resolution;
            var bmp = ImagesUtil.ConvertToAvaloniaBitmap(summary.FirtDicomMetadata);
            ImageInfo.Source = bmp ;
            ViewDicomButton.IsEnabled = true;
            ctx.SelectedFolder = item.Path;
        }
    }

    private async void ViewDicomButton_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel ctx)
        {
            var viewer =  new DicomViewer(ctx.SelectedFolder);
            viewer.ShowDialog<bool>(this);
        }
       
    }
    #endregion Events

    private void LoadDirectory(string path)
    {
        if (DataContext is MainWindowViewModel ctx)
        {
            ctx.Folders.Clear();

            foreach (var dir in Directory.GetDirectories(path))
            {
                var dicomFiles = Directory.GetFiles(dir, "*.dcm");
                if (dicomFiles.Length <= 10) continue;

                ctx.Folders.Add(new DicomItem(dir, new DirectoryInfo(dir).Name, "Folder", dicomFiles.Length));
            }
        }
    }
}