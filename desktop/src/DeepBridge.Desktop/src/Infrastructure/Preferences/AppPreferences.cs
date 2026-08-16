using System.Collections.Generic;

namespace DeepBridge.Desktop.Infrastructure.Preferences;

// A folder path is not health data (docs/COMPLIANCE.md): nothing here needs a schema or a
// migration, hence a JSON file rather than a database.
public sealed class AppPreferences
{
    public string? LastRootFolder { get; set; }

    public List<string> RecentFolders { get; set; } = [];

    public List<RecentStudy> RecentStudies { get; set; } = [];
}
