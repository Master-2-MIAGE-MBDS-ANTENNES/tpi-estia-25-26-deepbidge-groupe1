namespace DeepBridge.Dicom.Domain.Models;

public class NeckDetectionResult
{
    public int NeckTop { get; set; }
    public int BestSlice { get; set; }
    public int NeckBottom { get; set; }
    public Dictionary<int, double> SliceRatios { get; set; } = new();
}
