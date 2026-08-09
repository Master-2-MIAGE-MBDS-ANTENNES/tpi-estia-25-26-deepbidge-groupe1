namespace DeepBridge.Dicom.Domain.Models;

public class DicomItem
{
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
    public int FileCount { get; set; }

    public DicomItem(string path, string name, string type, int fileCount)
    {
        Path = path;
        Name = name;
        Type = type;
        FileCount = fileCount;
    }
}
