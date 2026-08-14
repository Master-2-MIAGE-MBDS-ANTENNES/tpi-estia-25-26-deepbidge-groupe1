using DeepBridge.Desktop.Infrastructure.Preferences;
using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Tests;

public class MainWindowViewModelTests
{
    // Store substitué : pas de fichier réel, comme FakeApiClient pour StenosisAnalysisViewModel.
    private sealed class FakePreferencesStore : IPreferencesStore
    {
        private AppPreferences _stored = new();

        public int SaveCalls { get; private set; }

        public AppPreferences Load() => _stored;

        public void Save(AppPreferences preferences)
        {
            SaveCalls++;
            _stored = preferences;
        }
    }


    [Fact]
    public void LoadFolders_IncludesOnlyFoldersAboveTheMinimumFileCount()
    {
        var root = Directory.CreateTempSubdirectory("main-window-vm-tests-");
        try
        {
            CreateFolderWithDicomFiles(root.FullName, "series-large", fileCount: 15);
            CreateFolderWithDicomFiles(root.FullName, "series-small", fileCount: 3);

            var vm = new MainWindowViewModel(new FakePreferencesStore());
            vm.LoadFolders(root.FullName);

            var item = Assert.Single(vm.Folders);
            Assert.Equal("series-large", item.Name);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void LoadFolders_ClearsPreviousFolders_OnEachCall()
    {
        var root = Directory.CreateTempSubdirectory("main-window-vm-tests-");
        try
        {
            CreateFolderWithDicomFiles(root.FullName, "series-a", fileCount: 15);
            var vm = new MainWindowViewModel(new FakePreferencesStore());
            vm.LoadFolders(root.FullName);
            Assert.Single(vm.Folders);

            vm.LoadFolders(root.FullName);

            Assert.Single(vm.Folders);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void LoadFolders_OnASeriesFolder_TellsToPickTheParent()
    {
        var root = Directory.CreateTempSubdirectory("main-window-vm-tests-");
        try
        {
            // Le cas vécu : l'utilisateur sélectionne la série elle-même, pas son parent.
            CreateFolderWithDicomFiles(root.FullName, ".", fileCount: 40);

            var vm = new MainWindowViewModel(new FakePreferencesStore());
            vm.LoadFolders(root.FullName);

            Assert.Empty(vm.Folders);
            Assert.Contains("40 coupes", vm.FolderHint);
            Assert.Contains("parent", vm.FolderHint);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void LoadFolders_OnAFolderWithoutSeries_SaysWhatToSelect()
    {
        var root = Directory.CreateTempSubdirectory("main-window-vm-tests-");
        try
        {
            CreateFolderWithDicomFiles(root.FullName, "series-small", fileCount: 3);

            var vm = new MainWindowViewModel(new FakePreferencesStore());
            vm.LoadFolders(root.FullName);

            Assert.Empty(vm.Folders);
            Assert.Contains("parent", vm.FolderHint);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void LoadFolders_WithSeries_LeavesNoHint()
    {
        var root = Directory.CreateTempSubdirectory("main-window-vm-tests-");
        try
        {
            CreateFolderWithDicomFiles(root.FullName, "series-large", fileCount: 15);

            var vm = new MainWindowViewModel(new FakePreferencesStore());
            vm.LoadFolders(root.FullName);

            Assert.Empty(vm.FolderHint);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void Constructor_WithALastRootFolderThatStillExists_ReopensItWithoutBeingAsked()
    {
        var root = Directory.CreateTempSubdirectory("main-window-vm-tests-");
        try
        {
            CreateFolderWithDicomFiles(root.FullName, "series-large", fileCount: 15);
            var store = new FakePreferencesStore();
            store.Save(new AppPreferences { LastRootFolder = root.FullName });

            var vm = new MainWindowViewModel(store);

            Assert.Equal(root.FullName, vm.DefaultDirectory);
            var item = Assert.Single(vm.Folders);
            Assert.Equal("series-large", item.Name);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void Constructor_WithALastRootFolderThatNoLongerExists_StartsEmptyInstead()
    {
        var store = new FakePreferencesStore();
        store.Save(new AppPreferences { LastRootFolder = @"C:\does-not-exist-" + Guid.NewGuid() });

        var vm = new MainWindowViewModel(store);

        Assert.Empty(vm.Folders);
    }

    [Fact]
    public void OpenRootFolder_RecordsItAsTheMostRecentFolder()
    {
        var root = Directory.CreateTempSubdirectory("main-window-vm-tests-");
        try
        {
            var store = new FakePreferencesStore();
            var vm = new MainWindowViewModel(store);

            vm.OpenRootFolder(root.FullName);

            Assert.Equal(root.FullName, vm.DefaultDirectory);
            Assert.Equal(root.FullName, Assert.Single(vm.RecentFolders));
            Assert.Equal(1, store.SaveCalls);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void OpenRootFolder_OnAFolderAlreadyRecent_MovesItToTheFrontInsteadOfDuplicating()
    {
        var root = Directory.CreateTempSubdirectory("main-window-vm-tests-");
        try
        {
            var a = Directory.CreateDirectory(Path.Combine(root.FullName, "a")).FullName;
            var b = Directory.CreateDirectory(Path.Combine(root.FullName, "b")).FullName;
            var vm = new MainWindowViewModel(new FakePreferencesStore());
            vm.OpenRootFolder(a);
            vm.OpenRootFolder(b);

            vm.OpenRootFolder(a);

            Assert.Equal([a, b], vm.RecentFolders);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void OpenRootFolder_PastTheCap_DropsTheOldestFolder()
    {
        var root = Directory.CreateTempSubdirectory("main-window-vm-tests-");
        try
        {
            var folders = Enumerable.Range(0, 6)
                .Select(i => Directory.CreateDirectory(Path.Combine(root.FullName, $"folder-{i}")).FullName)
                .ToArray();
            var vm = new MainWindowViewModel(new FakePreferencesStore());

            foreach (var folder in folders)
            {
                vm.OpenRootFolder(folder);
            }

            Assert.Equal(5, vm.RecentFolders.Count);
            Assert.DoesNotContain(folders[0], vm.RecentFolders);
            Assert.Equal(folders[5], vm.RecentFolders[0]);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void RememberOpenedStudy_OnAStudyAlreadyRecent_MovesItToTheFrontInsteadOfDuplicating()
    {
        var vm = new MainWindowViewModel(new FakePreferencesStore());
        vm.RememberOpenedStudy(new RecentStudy { Path = @"C:\study-a" });
        vm.RememberOpenedStudy(new RecentStudy { Path = @"C:\study-b" });

        vm.RememberOpenedStudy(new RecentStudy { Path = @"C:\study-a", PatientPseudonym = "CT_42" });

        Assert.Equal(2, vm.RecentStudies.Count);
        Assert.Equal(@"C:\study-a", vm.RecentStudies[0].Path);
        Assert.Equal("CT_42", vm.RecentStudies[0].PatientPseudonym);
    }

    [Fact]
    public void RememberOpenedStudy_PastTheCap_DropsTheOldestStudy()
    {
        var vm = new MainWindowViewModel(new FakePreferencesStore());

        for (int i = 0; i < 11; i++)
        {
            vm.RememberOpenedStudy(new RecentStudy { Path = $@"C:\study-{i}" });
        }

        Assert.Equal(10, vm.RecentStudies.Count);
        Assert.DoesNotContain(vm.RecentStudies, s => s.Path == @"C:\study-0");
        Assert.Equal(@"C:\study-10", vm.RecentStudies[0].Path);
    }

    private static void CreateFolderWithDicomFiles(string root, string name, int fileCount)
    {
        var dir = Path.Combine(root, name);
        Directory.CreateDirectory(dir);
        for (int i = 0; i < fileCount; i++)
        {
            File.WriteAllText(Path.Combine(dir, $"slice{i}.dcm"), "");
        }
    }
}
