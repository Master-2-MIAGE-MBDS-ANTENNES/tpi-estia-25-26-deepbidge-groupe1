namespace DeepBridge.DicomCore.Models;

// DTO pure : le parsing d'un DICOMObject brut vit dans Reading/DicomMetadataMapper.cs,
// pour que ce type reste sans dependance EvilDICOM ni comportement d'I/O.
public class DicomMetadata
{
    public string PatientID { get; set; } = string.Empty;
    public string PatientName { get; set; } = string.Empty;
    public string PatientSex { get; set; } = string.Empty;
    public string Modality { get; set; } = string.Empty;
    public int Series { get; set; }
    public string SeriesTime { get; set; } = string.Empty;
    public string ContentTime { get; set; } = string.Empty;
    public int Rows { get; set; }
    public int Columns { get; set; }
    public int WindowCenter { get; set; }
    public int WindowWidth { get; set; }
    public double SliceThickness { get; set; }        // (0018,0050) DS
    public double SliceLocation { get; set; }         // (0020,1041) DS
    public double PixelSpacing { get; set; }        // (0028,0030) DS[2]
    public List<byte> PixelData { get; set; } = new();
    public int BitsAllocated { get; set; }
    public int BitsStored { get; set; }
    public int HighBit { get; set; }
    public int PixelRepresentation { get; set; }
    public double RescaleIntercept { get; set; }
    public double RescaleSlope { get; set; }
}
