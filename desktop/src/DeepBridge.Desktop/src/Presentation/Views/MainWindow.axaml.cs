using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DeepBridge.Dicom.Models;
using DeepBridge.Desktop.Infrastructure.Preferences;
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
            ctx.OpenRootFolder(folders[0].Path.LocalPath);
        }
    }

    // Reouvre un dossier deja visite sans repasser par le selecteur natif (#25).
    private void RecentFoldersList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not ListBox listBox)
        {
            return;
        }

        if (listBox.SelectedItem is string path && DataContext is MainWindowViewModel ctx)
        {
            ctx.OpenRootFolder(path);
        }

        listBox.SelectedItem = null;
    }

    // Reouvre directement l'etude, sans repasser par la liste des dossiers d'un parent (#25).
    private async void RecentStudiesList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not ListBox listBox)
        {
            return;
        }

        if (listBox.SelectedItem is RecentStudy study && DataContext is MainWindowViewModel ctx)
        {
            await OpenStudyAsync(ctx, study.Path);
        }

        listBox.SelectedItem = null;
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
            await OpenStudyAsync(ctx, ctx.SelectedFolder);
        }
    }

    // Point d'entree commun a l'ouverture depuis la liste, le double-clic, et les etudes
    // recentes (#25) : la plage retenue n'est connue qu'a la fermeture de la fenetre d'analyse.
    private async Task OpenStudyAsync(MainWindowViewModel ctx, string path)
    {
        DicomViewer viewer;
        try
        {
            viewer = new DicomViewer(path);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException)
        {
            // Séries mélangées ou dossier illisible : le dire, plutôt que fermer l'application.
            ctx.FolderHint = $"Série inexploitable : {exception.Message}";
            return;
        }

        await viewer.ShowDialog<bool>(this);

        if (viewer.DataContext is DicomViewerViewModel viewerCtx && viewerCtx.Dicoms.Length > 0)
        {
            ctx.RememberOpenedStudy(new RecentStudy
            {
                Path = path,
                PatientPseudonym = viewerCtx.PatientId,
                StudyDate = viewerCtx.StudyDate,
                MinSlice = viewerCtx.MinSlice,
                MaxSlice = viewerCtx.MaxSlice,
            });
        }
    }
    #endregion Events
}
