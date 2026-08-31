using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeepBridge.Desktop.Infrastructure.Preferences;

namespace DeepBridge.Desktop.Presentation.ViewModels;

/// <summary>
/// Owns the one study that can be open at a time. The series picker stays mounted permanently
/// (it is a sidebar, not a page); opening a series fills <see cref="CurrentStudy"/> next to it.
/// </summary>
public partial class ShellViewModel : ObservableObject
{
    /// <summary>Always on screen: coming back to it must not re-read the folder or lose the
    /// selection the user just made.</summary>
    public MainWindowViewModel Picker { get; }

    /// <summary>Null until a series is opened. The workspace shows an empty state instead.</summary>
    [ObservableProperty]
    private DicomViewerViewModel? _currentStudy;

    /// <summary>Whether the sidebar takes its full width. Collapsing it hands the whole window
    /// to the study once one is open, without losing the picker's state underneath.</summary>
    [ObservableProperty]
    private bool _isSidebarExpanded = true;

    private string _studyPath = string.Empty;

    public ShellViewModel() : this(new JsonPreferencesStore(), null)
    {
    }

    /// <param name="pickFolder">Opens the system folder picker; only a view can do that.</param>
    public ShellViewModel(IPreferencesStore preferencesStore, Func<Task<string?>>? pickFolder)
    {
        Picker = new MainWindowViewModel(preferencesStore, pickFolder, OpenStudyAsync);
    }

    [RelayCommand]
    private void ToggleSidebar() => IsSidebarExpanded = !IsSidebarExpanded;

    // The cervical range is only known after neck detection, so the outgoing study is recorded
    // here rather than when it was opened.
    private async Task OpenStudyAsync(string path)
    {
        RememberCurrentStudy();

        // A fresh view model per study: a previous series' slices, masks and analysis have
        // nothing to do with this one.
        CurrentStudy?.Cancel();

        var study = new DicomViewerViewModel();
        _studyPath = path;
        CurrentStudy = study;

        await study.OpenAsync(path);
    }

    private void RememberCurrentStudy()
    {
        if (CurrentStudy is not { Dicoms.Length: > 0 } study)
        {
            return;
        }

        Picker.RememberOpenedStudy(new RecentStudy
        {
            Path = _studyPath,
            PatientPseudonym = study.PatientId,
            StudyDate = study.StudyDate,
            MinSlice = study.MinSlice,
            MaxSlice = study.MaxSlice,
        });
    }
}
