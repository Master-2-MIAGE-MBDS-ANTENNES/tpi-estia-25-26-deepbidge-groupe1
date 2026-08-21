using DeepBridge.Desktop.Infrastructure.Preferences;
using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Tests;

// The picker is always mounted; these are the two transitions CurrentStudy goes through.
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
    public void StartsWithNoStudyOpen()
    {
        var shell = CreateShell();

        Assert.NotNull(shell.Picker);
        Assert.Null(shell.CurrentStudy);
    }

    [Fact]
    public async Task OpeningAStudy_FillsCurrentStudy()
    {
        var shell = CreateShell();

        // An unreadable path: the study still has to come up, carrying the failure.
        await shell.Picker.OpenStudyCommand.ExecuteAsync(@"C:\does-not-exist-" + Guid.NewGuid());

        var study = Assert.IsType<DicomViewerViewModel>(shell.CurrentStudy);
        Assert.True(study.IsLoading);
        Assert.Contains("illisible", study.LoadingStatus);
    }

    [Fact]
    public async Task OpeningAnotherStudy_RecordsNothingForAStudyThatNeverRead()
    {
        var shell = CreateShell();
        await shell.Picker.OpenStudyCommand.ExecuteAsync(@"C:\does-not-exist-" + Guid.NewGuid());

        await shell.Picker.OpenStudyCommand.ExecuteAsync(@"C:\does-not-exist-" + Guid.NewGuid());

        Assert.Empty(shell.Picker.RecentStudies);
    }
}
