using DeepBridge.DicomCore.Models;
using EvilDICOM.Core;
using EvilDICOM.Core.Helpers;

namespace DeepBridge.DicomCore.Reading;

public static class DicomMetadataMapper
{
    public static DicomMetadata FromDicomObject(DICOMObject dicomObject)
    {
        var pixelSpacingRaw = dicomObject.FindFirst(TagHelper.PixelSpacing)?.DData?.ToString();

        return new DicomMetadata
        {
            PatientID = dicomObject.FindFirst(TagHelper.PatientID)?.DData.ToString() ?? "",
            PatientName = dicomObject.FindFirst(TagHelper.PatientName)?.DData.ToString() ?? "",
            PatientSex = dicomObject.FindFirst(TagHelper.PatientSex)?.DData.ToString() ?? "",
            Modality = dicomObject.FindFirst(TagHelper.Modality)?.DData.ToString() ?? "",
            Series = Convert.ToInt32(dicomObject.FindFirst(TagHelper.SeriesNumber)?.DData ?? 0),
            SeriesTime = dicomObject.FindFirst(TagHelper.SeriesTime)?.DData.ToString() ?? "",
            ContentTime = dicomObject.FindFirst(TagHelper.ContentTime)?.DData.ToString() ?? "",
            Rows = Convert.ToInt32(dicomObject.FindFirst(TagHelper.Rows)?.DData ?? 0),
            Columns = Convert.ToInt32(dicomObject.FindFirst(TagHelper.Columns)?.DData ?? 0),
            WindowCenter = Convert.ToInt32(dicomObject.FindFirst(TagHelper.WindowCenter)?.DData ?? 0),
            WindowWidth = Convert.ToInt32(dicomObject.FindFirst(TagHelper.WindowWidth)?.DData ?? 0),
            SliceThickness = Convert.ToDouble(dicomObject.FindFirst(TagHelper.SliceThickness)?.DData ?? 0),
            SliceLocation = Convert.ToDouble(dicomObject.FindFirst(TagHelper.SliceLocation)?.DData ?? 0),
            PixelSpacing = pixelSpacingRaw is not null ? double.Parse(pixelSpacingRaw.Split('\\')[0]) : 0,
            PixelData = (List<byte>)dicomObject.FindFirst(TagHelper.PixelData).DData_,
            BitsAllocated = Convert.ToInt32(dicomObject.FindFirst(TagHelper.BitsAllocated).DData),
            BitsStored = Convert.ToInt32(dicomObject.FindFirst(TagHelper.BitsStored).DData),
            HighBit = Convert.ToInt32(dicomObject.FindFirst(TagHelper.HighBit).DData),
            PixelRepresentation = Convert.ToInt32(dicomObject.FindFirst(TagHelper.PixelRepresentation).DData),
            RescaleIntercept = Convert.ToDouble(dicomObject.FindFirst(TagHelper.RescaleIntercept).DData),
            RescaleSlope = Convert.ToDouble(dicomObject.FindFirst(TagHelper.RescaleSlope).DData),
        };
    }
}
