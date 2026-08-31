namespace DeepBridge.Desktop.Infrastructure.Preferences;

// Injected into MainWindowViewModel so it can be tested without touching the disk.
public interface IPreferencesStore
{
    AppPreferences Load();

    void Save(AppPreferences preferences);
}
