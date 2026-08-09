namespace DeepBridge.Dicom.Domain.Models;

// Pure DTO. Parsing lives in Reading/DicomMetadataMapper.cs so this type
// stays free of EvilDICOM and I/O.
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
    // (0028,0030) DS[2] — mm between row centers / column centers. Pixels are not
    // guaranteed square. Null when the tag is missing: no invented default.
    public double? PixelSpacingRow { get; set; }
    public double? PixelSpacingColumn { get; set; }
    public DateTime? StudyDate { get; set; }          // (0008,0020) DA
    public DateTime? PatientBirthDate { get; set; }   // (0010,0030) DA
    // (0010,1010) AS, or derived from birth date + study date. Null if neither is present.
    public int? PatientAgeYears { get; set; }
    public List<byte> PixelData { get; set; } = new();
    public int BitsAllocated { get; set; }
    public int BitsStored { get; set; }
    public int HighBit { get; set; }
    public int PixelRepresentation { get; set; }
    public double RescaleIntercept { get; set; }
    public double RescaleSlope { get; set; }
}
