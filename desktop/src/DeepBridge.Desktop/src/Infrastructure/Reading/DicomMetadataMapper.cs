using System;
using System.Collections;
using System.Collections.Generic;
using DeepBridge.Dicom.Models;
using EvilDICOM.Core;
using EvilDICOM.Core.Helpers;
using Tag = EvilDICOM.Core.Element.Tag;

namespace DeepBridge.Desktop.Infrastructure.Reading;

public static class DicomMetadataMapper
{
    public static DicomMetadata FromDicomObject(DICOMObject dicomObject)
    {
        var pixelSpacing = ReadPixelSpacing(dicomObject);
        var birthDate = ReadDate(dicomObject, TagHelper.PatientBirthDate);
        var studyDate = ReadDate(dicomObject, TagHelper.StudyDate);
        var ageRaw = dicomObject.FindFirst(TagHelper.PatientAge)?.DData?.ToString();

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
            PixelSpacingRow = pixelSpacing?.Row,
            PixelSpacingColumn = pixelSpacing?.Column,
            StudyDate = studyDate,
            PatientBirthDate = birthDate,
            PatientAgeYears = ParseAgeString(ageRaw) ?? AgeInYearsAt(birthDate, studyDate),
            PixelData = (List<byte>)dicomObject.FindFirst(TagHelper.PixelData).DData_,
            BitsAllocated = Convert.ToInt32(dicomObject.FindFirst(TagHelper.BitsAllocated).DData),
            BitsStored = Convert.ToInt32(dicomObject.FindFirst(TagHelper.BitsStored).DData),
            HighBit = Convert.ToInt32(dicomObject.FindFirst(TagHelper.HighBit).DData),
            PixelRepresentation = Convert.ToInt32(dicomObject.FindFirst(TagHelper.PixelRepresentation).DData),
            RescaleIntercept = Convert.ToDouble(dicomObject.FindFirst(TagHelper.RescaleIntercept).DData),
            RescaleSlope = Convert.ToDouble(dicomObject.FindFirst(TagHelper.RescaleSlope).DData),
        };
    }

    // (0028,0030) carries two decimals: row spacing then column spacing.
    // A partial or non-positive pair is treated as absent, never half-read.
    private static (double Row, double Column)? ReadPixelSpacing(DICOMObject dicomObject)
    {
        if (dicomObject.FindFirst(TagHelper.PixelSpacing)?.DData_ is not IList values || values.Count < 2)
        {
            return null;
        }

        double row = Convert.ToDouble(values[0]);
        double column = Convert.ToDouble(values[1]);
        return row > 0 && column > 0 ? (row, column) : null;
    }

    private static DateTime? ReadDate(DICOMObject dicomObject, Tag tag) =>
        dicomObject.FindFirst(tag)?.DData as DateTime?;

    // DICOM AS is nnn followed by D/W/M/Y ("065Y"). Anything else yields null, not a guess.
    private static int? ParseAgeString(string? raw)
    {
        raw = raw?.Trim();
        if (raw is null || raw.Length < 2 || !int.TryParse(raw[..^1], out int value))
        {
            return null;
        }

        return char.ToUpperInvariant(raw[^1]) switch
        {
            'Y' => value,
            'M' => value / 12,
            'W' => value / 52,
            'D' => value / 365,
            _ => null,
        };
    }

    private static int? AgeInYearsAt(DateTime? birthDate, DateTime? reference)
    {
        if (birthDate is not { } birth || reference is not { } at || at < birth)
        {
            return null;
        }

        int years = at.Year - birth.Year;
        return at < birth.AddYears(years) ? years - 1 : years;
    }
}
