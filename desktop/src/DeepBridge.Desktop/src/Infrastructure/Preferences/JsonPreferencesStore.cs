using System;
using System.IO;
using System.Text.Json;

namespace DeepBridge.Desktop.Infrastructure.Preferences;

// Pas de schema, pas de migration (#25) : un fichier JSON sous le profil utilisateur. Des
// preferences absentes ou illisibles ne doivent jamais empecher l'application de demarrer,
// elles reviennent alors aux valeurs par defaut.
public sealed class JsonPreferencesStore : IPreferencesStore
{
    private readonly string _filePath;

    public JsonPreferencesStore() : this(DefaultFilePath())
    {
    }

    public JsonPreferencesStore(string filePath)
    {
        _filePath = filePath;
    }

    private static string DefaultFilePath()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "DeepBridge", "preferences.json");
    }

    public AppPreferences Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return new AppPreferences();
            }

            string json = File.ReadAllText(_filePath);
            return JsonSerializer.Deserialize<AppPreferences>(json) ?? new AppPreferences();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new AppPreferences();
        }
    }

    public void Save(AppPreferences preferences)
    {
        try
        {
            string? directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonSerializer.Serialize(preferences, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_filePath, json);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Ne pas se souvenir du dernier dossier n'est jamais une raison de faire tomber
            // l'application au milieu d'une session.
        }
    }
}
