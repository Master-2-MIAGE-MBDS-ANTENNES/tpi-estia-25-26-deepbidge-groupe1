using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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

    /// <summary>Opens the system folder picker, which only a view can do. Null in tests.</summary>
    private readonly Func<Task<string?>>? _pickFolder;

    /// <summary>Hands a folder to the shell, which owns navigation. Null in tests.</summary>
    private readonly Func<string, Task>? _openStudy;

    [ObservableProperty]
    private string _defaultDirectory = string.Empty;

    public ObservableCollection<DicomItem> Folders { get; } = new();

    [ObservableProperty]
    private string _selectedFolder = string.Empty;

    /// <summary>Bound to the list's selection: the list reports, the view model reacts.</summary>
    [ObservableProperty]
    private DicomItem? _selectedItem;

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

    public MainWindowViewModel(
        IPreferencesStore preferencesStore,
        Func<Task<string?>>? pickFolder = null,
        Func<string, Task>? openStudy = null)
    {
        _preferencesStore = preferencesStore;
        _pickFolder = pickFolder;
        _openStudy = openStudy;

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
            OpenRootFolder(preferences.LastRootFolder);
        }
    }

    /// <summary>The single path in: file picker, recent folder, or last folder at startup. It
    /// reports every read failure through <see cref="FolderHint"/> rather than throwing, because
    /// two of its three callers are commands with nowhere to throw.</summary>
    [RelayCommand]
    public void OpenRootFolder(string path)
    {
        DefaultDirectory = path;
        try
        {
            LoadFolders(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Folders.Clear();
            HasSelection = false;
            FolderHint = $"Dossier illisible : {exception.Message}";
        }

        RememberRootFolder(path);
    }

    [RelayCommand]
    private async Task BrowseAsync()
    {
        if (_pickFolder is null)
        {
            return;
        }

        if (await _pickFolder() is string path)
        {
            OpenRootFolder(path);
        }
    }

    /// <summary>Opens a study, from the list selection or from the recent list.</summary>
    [RelayCommand]
    private async Task OpenStudyAsync(string? path)
    {
        if (_openStudy is null || string.IsNullOrEmpty(path))
        {
            return;
        }

        try
        {
            await _openStudy(path);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException)
        {
            FolderHint = $"Série inexploitable : {exception.Message}";
        }
    }

    /// <summary>Opens whatever is selected. Bound to the button and to the row's double-tap.</summary>
    [RelayCommand]
    private Task OpenSelectedAsync() =>
        HasSelection ? OpenStudyAsync(SelectedFolder) : Task.CompletedTask;

    partial void OnSelectedItemChanged(DicomItem? value)
    {
        if (value is not null)
        {
            SelectFolder(value);
        }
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
        // Broad on purpose: a malformed .dcm makes the EvilDICOM parser throw anything, and a
        // browser must survive a bad file in the tree, not close on the click that selects it.
        catch (Exception exception)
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
