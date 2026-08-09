namespace DeepBridge.Dicom.Domain.Models;

public class WindowingPreset
{
    public string Label { get; set; }
    public int Width { get; set; }
    public int Center { get; set; }

    public WindowingPreset(string label, int width, int center)
    {
        Label = label;
        Width = width;
        Center = center;
    }
}
