namespace DeepBridge.Desktop.Infrastructure.Preferences;

// Injecte dans MainWindowViewModel comme IStenosisApiClient l'est dans StenosisAnalysisViewModel :
// le ViewModel se teste sans toucher le disque.
public interface IPreferencesStore
{
    AppPreferences Load();

    void Save(AppPreferences preferences);
}
