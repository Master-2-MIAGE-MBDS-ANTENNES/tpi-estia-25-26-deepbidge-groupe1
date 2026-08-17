using System;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeepBridge.Desktop.Infrastructure.Preferences;

namespace DeepBridge.Desktop.Presentation.ViewModels;

/// <summary>
/// Owns navigation between the two pages, so neither page knows the other exists and nothing
/// opens a second window. <see cref="CurrentPage"/> is a view model; App.axaml says which view
/// draws it.
/// </summary>
public partial class ShellViewModel : ObservableObject
{
    /// <summary>Kept alive across navigation: coming back to the list must not re-read the
    /// folder or lose the selection the user just made.</summary>
    public MainWindowViewModel Picker { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoBack))]
    private object? _currentPage;

    public bool CanGoBack => CurrentPage is DicomViewerViewModel;

    private string _studyPath = string.Empty;

    public ShellViewModel() : this(new JsonPreferencesStore(), null)
    {
    }

    /// <param name="pickFolder">Opens the system folder picker; only a view can do that.</param>
    public ShellViewModel(IPreferencesStore preferencesStore, Func<Task<string?>>? pickFolder)
    {
        Picker = new MainWindowViewModel(preferencesStore, pickFolder, OpenStudyAsync);
        CurrentPage = Picker;
    }

    private async Task OpenStudyAsync(string path)
    {
        // A fresh view model per study: a previous series' slices, masks and analysis have
        // nothing to do with this one.
        (CurrentPage as DicomViewerViewModel)?.Cancel();

        var study = new DicomViewerViewModel();
        _studyPath = path;
        CurrentPage = study;

        // Reading and analysing belong to the page; the shell only says which page is up. The
        // title bar binds straight to the study's own Title, so there is nothing to push back.
        await study.OpenAsync(path);
    }

    // The cervical range is only known after neck detection, so the study is recorded on the way
    // out rather than on the way in.
    [RelayCommand]
    private void GoBack()
    {
        if (CurrentPage is not DicomViewerViewModel study)
        {
            return;
        }

        study.Cancel();

        if (study.Dicoms.Length > 0)
        {
            Picker.RememberOpenedStudy(new RecentStudy
            {
                Path = _studyPath,
                PatientPseudonym = study.PatientId,
                StudyDate = study.StudyDate,
                MinSlice = study.MinSlice,
                MaxSlice = study.MaxSlice,
            });
        }

        CurrentPage = Picker;
    }
}
