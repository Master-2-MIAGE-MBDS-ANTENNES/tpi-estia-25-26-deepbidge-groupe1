namespace DeepBridge.Desktop.Infrastructure.Preferences;

// What may survive between launches (docs/COMPLIANCE.md): the path, the DICOM pseudonym
// already on screen, the study date, and the cervical range. Never a computed identity field.
public sealed class RecentStudy
{
    public string Path { get; set; } = string.Empty;

    public string PatientPseudonym { get; set; } = string.Empty;

    public string StudyDate { get; set; } = string.Empty;

    public int MinSlice { get; set; }

    public int MaxSlice { get; set; }
}
