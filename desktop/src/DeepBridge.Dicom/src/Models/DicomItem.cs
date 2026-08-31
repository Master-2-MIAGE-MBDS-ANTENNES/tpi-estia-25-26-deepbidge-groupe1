namespace DeepBridge.Dicom.Models;

public class DicomItem
{
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
    public int FileCount { get; set; }

    /// <summary>Read from the folder's first file. Null when the header could not be read: the
    /// folder still shows up in the list, just without a patient label.</summary>
    public string? PatientId { get; set; }

    public string? Modality { get; set; }

    /// <summary>The patient ID when it could be read, the raw series UID (Name) otherwise: a row
    /// always shows something, never a blank.</summary>
    public string DisplayLabel => string.IsNullOrWhiteSpace(PatientId) ? Name : PatientId;

    public DicomItem(string path, string name, string type, int fileCount, string? patientId = null, string? modality = null)
    {
        Path = path;
        Name = name;
        Type = type;
        FileCount = fileCount;
        PatientId = patientId;
        Modality = modality;
    }
}
