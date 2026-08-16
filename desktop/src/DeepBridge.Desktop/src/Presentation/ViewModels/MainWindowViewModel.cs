using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using DeepBridge.Dicom.Models;
using DeepBridge.Desktop.Infrastructure.Preferences;
using DeepBridge.Desktop.Infrastructure.Reading;
using DeepBridge.Desktop.Infrastructure.Rendering;

namespace DeepBridge.Desktop.Presentation.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private const int MaxRecentFolders = 5;

    private const int MaxRecentStudies = 10;

    private readonly IPreferencesStore _preferencesStore;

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

    /// <summary>Why the list is empty, and what to do. Empty when there is nothing to report.</summary>
    [ObservableProperty]
    private string _folderHint = string.Empty;

    /// <summary>Most recent first.</summary>
    public ObservableCollection<string> RecentFolders { get; } = new();

    public ObservableCollection<RecentStudy> RecentStudies { get; } = new();

    public MainWindowViewModel() : this(new JsonPreferencesStore())
    {
    }

    public MainWindowViewModel(IPreferencesStore preferencesStore)
    {
        _preferencesStore = preferencesStore;

        var preferences = _preferencesStore.Load();
        foreach (var folder in preferences.RecentFolders)
        {
            RecentFolders.Add(folder);
        }

        foreach (var study in preferences.RecentStudies)
        {
            RecentStudies.Add(study);
        }

        // A vanished last folder (unplugged drive, dropped share) must not block startup.
        if (!string.IsNullOrEmpty(preferences.LastRootFolder) && Directory.Exists(preferences.LastRootFolder))
        {
            try
            {
                OpenRootFolder(preferences.LastRootFolder);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                FolderHint = $"Dernier dossier illisible : {exception.Message}";
            }
        }
    }

    /// <summary>The single path in: file picker, recent folder, or last folder at startup.</summary>
    public void OpenRootFolder(string path)
    {
        DefaultDirectory = path;
        LoadFolders(path);
        RememberRootFolder(path);
    }

    public void LoadFolders(string path)
    {
        Folders.Clear();
        HasSelection = false;
        foreach (var item in DicomSeriesReader.ListDicomFolders(path))
        {
            Folders.Add(item);
        }

        FolderHint = Folders.Count > 0 ? string.Empty : ExplainEmptyList(path);
    }

    public void SelectFolder(DicomItem item)
    {
        SelectedFolder = item.Path;
        try
        {
            var summary = DicomSeriesReader.GetFolderSummary(item.Path);
            SelectedFolderSummary = summary;
            PreviewImage = summary.FirstDicomMetadata is not null
                ? AvaloniaBitmapConverter.ConvertToAvaloniaBitmap(summary.FirstDicomMetadata)
                : null;
            HasSelection = true;
            FolderHint = string.Empty;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            SelectedFolderSummary = null;
            PreviewImage = null;
            HasSelection = false;
            FolderHint = $"Série illisible : {exception.Message}";
        }
    }

    // The dataset tree is four levels deep and three of them yield an empty list, so the
    // wrong folder level is the most frequent cause.
    private static string ExplainEmptyList(string path)
    {
        int loose = DicomSeriesReader.CountDicomFiles(path);
        if (loose > 0)
        {
            return $"Ce dossier est une série ({loose} coupes) : sélectionnez son dossier parent, "
                 + "celui qui contient un sous-dossier par série.";
        }

        return "Aucune série d'au moins 10 coupes ici — sélectionnez le dossier parent des séries.";
    }

    /// <summary>Called once the study is closed: the cervical range is only known after neck
    /// detection has run.</summary>
    public void RememberOpenedStudy(RecentStudy study)
    {
        var existing = RecentStudies.FirstOrDefault(s => s.Path == study.Path);
        if (existing is not null)
        {
            RecentStudies.Remove(existing);
        }

        RecentStudies.Insert(0, study);
        while (RecentStudies.Count > MaxRecentStudies)
        {
            RecentStudies.RemoveAt(RecentStudies.Count - 1);
        }

        SavePreferences();
    }

    private void RememberRootFolder(string path)
    {
        var existing = RecentFolders.FirstOrDefault(f => f == path);
        if (existing is not null)
        {
            RecentFolders.Remove(existing);
        }

        RecentFolders.Insert(0, path);
        while (RecentFolders.Count > MaxRecentFolders)
        {
            RecentFolders.RemoveAt(RecentFolders.Count - 1);
        }

        SavePreferences();
    }

    private void SavePreferences()
    {
        _preferencesStore.Save(new AppPreferences
        {
            LastRootFolder = DefaultDirectory,
            RecentFolders = [.. RecentFolders],
            RecentStudies = [.. RecentStudies],
        });
    }
}
