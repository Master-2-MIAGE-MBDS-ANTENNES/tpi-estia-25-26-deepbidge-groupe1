using System.Collections.Generic;

namespace DeepBridge.Desktop.Infrastructure.Preferences;

// Un chemin de dossier n'est pas une donnee de sante (docs/COMPLIANCE.md #30/#25) : rien ici
// n'a besoin de schema ni de migration, c'est pourquoi c'est un fichier JSON et pas une base.
public sealed class AppPreferences
{
    public string? LastRootFolder { get; set; }

    public List<string> RecentFolders { get; set; } = [];

    public List<RecentStudy> RecentStudies { get; set; } = [];
}
