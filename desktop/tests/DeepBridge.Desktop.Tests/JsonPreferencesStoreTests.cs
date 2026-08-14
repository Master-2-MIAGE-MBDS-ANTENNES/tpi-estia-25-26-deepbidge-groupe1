using DeepBridge.Desktop.Infrastructure.Preferences;

namespace DeepBridge.Desktop.Tests;

public class JsonPreferencesStoreTests
{
    [Fact]
    public void Load_WithNoFileYet_ReturnsDefaults()
    {
        var root = Directory.CreateTempSubdirectory("preferences-tests-");
        try
        {
            var store = new JsonPreferencesStore(Path.Combine(root.FullName, "preferences.json"));

            var preferences = store.Load();

            Assert.Null(preferences.LastRootFolder);
            Assert.Empty(preferences.RecentFolders);
            Assert.Empty(preferences.RecentStudies);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void Load_WithCorruptedJson_ReturnsDefaultsInsteadOfThrowing()
    {
        var root = Directory.CreateTempSubdirectory("preferences-tests-");
        try
        {
            string path = Path.Combine(root.FullName, "preferences.json");
            File.WriteAllText(path, "{ not valid json");
            var store = new JsonPreferencesStore(path);

            var preferences = store.Load();

            Assert.Null(preferences.LastRootFolder);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void SaveThenLoad_RoundTripsEverything()
    {
        var root = Directory.CreateTempSubdirectory("preferences-tests-");
        try
        {
            // Le fichier et son dossier n'existent pas encore : Save doit les créer.
            string path = Path.Combine(root.FullName, "nested", "preferences.json");
            var store = new JsonPreferencesStore(path);
            var saved = new AppPreferences
            {
                LastRootFolder = @"C:\dataset\studies",
                RecentFolders = [@"C:\dataset\studies", @"C:\dataset\older"],
                RecentStudies =
                [
                    new RecentStudy
                    {
                        Path = @"C:\dataset\studies\CT_1",
                        PatientPseudonym = "CT_1",
                        StudyDate = "12/08/2026",
                        MinSlice = 120,
                        MaxSlice = 340,
                    },
                ],
            };

            store.Save(saved);
            var loaded = store.Load();

            Assert.Equal(saved.LastRootFolder, loaded.LastRootFolder);
            Assert.Equal(saved.RecentFolders, loaded.RecentFolders);
            Assert.Equal(saved.RecentStudies[0].Path, loaded.RecentStudies[0].Path);
            Assert.Equal(saved.RecentStudies[0].PatientPseudonym, loaded.RecentStudies[0].PatientPseudonym);
            Assert.Equal(saved.RecentStudies[0].MinSlice, loaded.RecentStudies[0].MinSlice);
            Assert.Equal(saved.RecentStudies[0].MaxSlice, loaded.RecentStudies[0].MaxSlice);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
