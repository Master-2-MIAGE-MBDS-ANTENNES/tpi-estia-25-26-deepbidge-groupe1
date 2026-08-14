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
    // Assez pour reperer un dossier ou une etude d'un coup d'oeil, pas assez pour que la liste
    // remplace la navigation qu'elle est censee eviter.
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

    /// <summary>Pourquoi la liste est vide, et quoi faire. Vide quand il n'y a rien à signaler.</summary>
    [ObservableProperty]
    private string _folderHint = string.Empty;

    /// <summary>Le plus recent en tete. Cliquer dessus rouvre le dossier sans repasser par le
    /// selecteur natif.</summary>
    public ObservableCollection<string> RecentFolders { get; } = new();

    /// <summary>Idem pour les etudes deja ouvertes : #25 partie 2.</summary>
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

        // Un dernier dossier disparu (cle USB debranchee, partage reseau coupe) ne doit pas
        // empecher l'application de s'ouvrir : au pire, on retombe sur un ecran vide a naviguer.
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

    /// <summary>Charge un dossier racine et le retient : chemin unique par lequel passer, que
    /// ce soit depuis le selecteur, un dossier recent, ou le dernier dossier au demarrage.</summary>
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
            // Une série illisible ne doit pas laisser l'écran vide sans un mot.
            SelectedFolderSummary = null;
            PreviewImage = null;
            HasSelection = false;
            FolderHint = $"Série illisible : {exception.Message}";
        }
    }

    // Le niveau de dossier choisi est la cause la plus fréquente : l'arborescence du dataset
    // fait quatre niveaux, et trois d'entre eux donnent une liste vide.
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

    /// <summary>Appele une fois l'etude fermee : #7 a montre que la plage cervicale retenue n'est
    /// connue qu'apres la detection du cou, donc jamais avant que la fenetre d'analyse se ferme.</summary>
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
