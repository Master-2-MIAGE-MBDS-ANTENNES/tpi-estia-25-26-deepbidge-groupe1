using System;
using System.Collections.ObjectModel;
using System.IO;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using DeepBridge.Dicom.Domain.Models;
using DeepBridge.Dicom.Infrastructure.Reading;
using DeepBridge.Desktop.Infrastructure.Rendering;

namespace DeepBridge.Desktop.Presentation.ViewModels;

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

    /// <summary>Pourquoi la liste est vide, et quoi faire. Vide quand il n'y a rien à signaler.</summary>
    [ObservableProperty]
    private string _folderHint = string.Empty;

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
}
