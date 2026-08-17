using DeepBridge.Desktop.Infrastructure.Preferences;
using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Tests;

// Navigation used to live in MainWindow.axaml.cs, where nothing could reach it. These are the
// three transitions the shell is responsible for.
public class ShellViewModelTests
{
    private sealed class FakePreferencesStore : IPreferencesStore
    {
        private AppPreferences _stored = new();

        public AppPreferences Load() => _stored;

        public void Save(AppPreferences preferences) => _stored = preferences;
    }

    private static ShellViewModel CreateShell() =>
        new(new FakePreferencesStore(), pickFolder: null);

    [Fact]
    public void StartsOnThePicker_WithNoWayBack()
    {
        var shell = CreateShell();

        Assert.Same(shell.Picker, shell.CurrentPage);
        Assert.False(shell.CanGoBack);
    }

    [Fact]
    public async Task OpeningAStudy_SwapsThePageAndOffersTheWayBack()
    {
        var shell = CreateShell();

        // An unreadable path: the page still has to come up, carrying the failure.
        await shell.Picker.OpenStudyCommand.ExecuteAsync(@"C:\does-not-exist-" + Guid.NewGuid());

        var study = Assert.IsType<DicomViewerViewModel>(shell.CurrentPage);
        Assert.True(shell.CanGoBack);
        Assert.True(study.IsLoading);
        Assert.Contains("illisible", study.LoadingStatus);
    }

    [Fact]
    public async Task GoingBack_ReturnsToThePicker_AndRecordsNothingForAStudyThatNeverRead()
    {
        var shell = CreateShell();
        await shell.Picker.OpenStudyCommand.ExecuteAsync(@"C:\does-not-exist-" + Guid.NewGuid());

        shell.GoBackCommand.Execute(null);

        Assert.Same(shell.Picker, shell.CurrentPage);
        Assert.False(shell.CanGoBack);
        Assert.Empty(shell.Picker.RecentStudies);
    }
}
