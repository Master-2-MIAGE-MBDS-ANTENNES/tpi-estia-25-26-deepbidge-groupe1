namespace DeepBridge.Core.Models;

public class OptimisationPreset
{
    public string Label { get; set; }
    public int Width { get; set; }
    public int Center { get; set; }

    public OptimisationPreset(string label, int width, int center)
    {
        Label = label;
        Width = width;
        Center = center;
    }
}