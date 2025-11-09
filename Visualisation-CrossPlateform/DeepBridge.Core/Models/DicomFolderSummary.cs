using System.Drawing;

namespace DeepBridge.Core.Models;

public class DicomFolderSummary
{
    public string Path { get; set; } = string.Empty;
    public int DicomFilesCount { get; set; } = 0;
    public double FolderSizeMB { get; set; } = 0.0;

    public string PatientID { get; set; } = string.Empty;
    public string PatientName { get; set; } = string.Empty;
    public string PatientSex { get; set; } = string.Empty;
    public string Modality { get; set; } = string.Empty;
    public string Resolution { get; set; } = string.Empty;
    
    public DicomMetadata FirtDicomMetadata{ get; set; }
}