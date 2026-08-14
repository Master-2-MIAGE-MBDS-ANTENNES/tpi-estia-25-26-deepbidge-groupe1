namespace DeepBridge.Desktop.Infrastructure.Preferences;

// Ce qui est autorise a survivre entre deux lancements sans condition supplementaire,
// docs/COMPLIANCE.md #30/#25 : le chemin, le pseudonyme DICOM deja affiche a l'ecran (jamais
// un champ d'identite calcule ici), la date d'examen, et la plage cervicale retenue.
public sealed class RecentStudy
{
    public string Path { get; set; } = string.Empty;

    public string PatientPseudonym { get; set; } = string.Empty;

    public string StudyDate { get; set; } = string.Empty;

    public int MinSlice { get; set; }

    public int MaxSlice { get; set; }
}
