using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Tests;

public class MainWindowViewModelTests
{
    [Fact]
    public void LoadFolders_IncludesOnlyFoldersAboveTheMinimumFileCount()
    {
        var root = Directory.CreateTempSubdirectory("main-window-vm-tests-");
        try
        {
            CreateFolderWithDicomFiles(root.FullName, "series-large", fileCount: 15);
            CreateFolderWithDicomFiles(root.FullName, "series-small", fileCount: 3);

            var vm = new MainWindowViewModel();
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
            var vm = new MainWindowViewModel();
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

            var vm = new MainWindowViewModel();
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

            var vm = new MainWindowViewModel();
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

            var vm = new MainWindowViewModel();
            vm.LoadFolders(root.FullName);

            Assert.Empty(vm.FolderHint);
        }
        finally
        {
            root.Delete(recursive: true);
        }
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
