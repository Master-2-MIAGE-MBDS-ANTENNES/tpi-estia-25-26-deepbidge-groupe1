using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using DeepBridge.DicomCore.Models;
using DeepBridge.DicomCore.Reading;
using DeepBridge.Desktop.Rendering;

namespace DeepBridge.Desktop.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    [ObservableProperty]
    private string _defaultDirectory = string.Empty;

    public ObservableCollection<DicomItem> Folders { get; } = new();

    [ObservableProperty]
    private string _selectedFolder = string.Empty;

    [ObservableProperty]
    private DicomFolderSummary? _selectedFolderSummary;

    [ObservableProperty]
    private Bitmap? _previewImage;

    [ObservableProperty]
    private bool _hasSelection;

    public void LoadFolders(string path)
    {
        Folders.Clear();
        foreach (var item in DicomSeriesReader.ListDicomFolders(path))
        {
            Folders.Add(item);
        }
    }

    public void SelectFolder(DicomItem item)
    {
        SelectedFolder = item.Path;
        var summary = DicomSeriesReader.GetFolderSummary(item.Path);
        SelectedFolderSummary = summary;
        PreviewImage = summary.FirstDicomMetadata is not null
            ? AvaloniaBitmapConverter.ConvertToAvaloniaBitmap(summary.FirstDicomMetadata)
            : null;
        HasSelection = true;
    }
}
