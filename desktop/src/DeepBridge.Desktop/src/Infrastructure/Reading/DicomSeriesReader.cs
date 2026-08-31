using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeepBridge.Dicom.Models;
using EvilDICOM.Core;

namespace DeepBridge.Desktop.Infrastructure.Reading;

public class DicomSeriesReader
{
    public static DicomFolderSummary GetFolderSummary(string path)
    {
        var dicomFiles = Directory.GetFiles(path, "*.dcm");
        if (dicomFiles.Length == 0)
        {
            throw new FileNotFoundException("No DICOM files found in the directory.");
        }

        var firstDicom = DICOMObject.Read(dicomFiles[0]);
        var metadata = DicomMetadataMapper.FromDicomObject(firstDicom);
        var summary = new DicomFolderSummary();
        summary.Path = path;
        summary.DicomFilesCount = dicomFiles.Length;
        summary.FolderSizeMB = dicomFiles.Sum(file => new FileInfo(file).Length) / 1024.0 / 1024.0;
        summary.PatientID = metadata.PatientID;
        summary.PatientName = metadata.PatientName;
        summary.PatientSex = metadata.PatientSex;
        summary.Modality = metadata.Modality;
        summary.Resolution = $"{metadata.Rows} x {metadata.Columns}";
        summary.FirstDicomMetadata = metadata;
        return summary;
    }

    public static DicomMetadata[] ReadAllDicomFiles(string path)
    {
        var dicomFiles = Directory.GetFiles(path, "*.dcm");
        var slices = dicomFiles.Select(f => DicomMetadataMapper.FromDicomObject(DICOMObject.Read(f)));
        return OrderAsValidatedSeries(slices);
    }

    // Rejects slices from another series, then sorts by physical position.
    public static DicomMetadata[] OrderAsValidatedSeries(IEnumerable<DicomMetadata> slices)
    {
        var array = slices.ToArray();
        if (array.Length == 0)
        {
            return array;
        }

        var seriesNumber = array[0].Series;
        foreach (var slice in array)
        {
            if (slice.Series != seriesNumber)
            {
                throw new InvalidOperationException("All DICOM files must be part of the same series.");
            }
        }

        return array.OrderBy(slice => slice.SliceLocation).ToArray();
    }

    // Lets the caller tell "wrong folder level" from "empty folder": a leaf series folder
    // holds the .dcm files itself, its parent holds the series folders.
    public static int CountDicomFiles(string path) => Directory.GetFiles(path, "*.dcm").Length;

    // Skips folders with few .dcm files (reports, annexes): a real cervical series has dozens.
    public static DicomItem[] ListDicomFolders(string rootPath, int minDicomFileCount = 10)
    {
        var items = new List<DicomItem>();

        foreach (var dir in Directory.GetDirectories(rootPath))
        {
            var dicomFiles = Directory.GetFiles(dir, "*.dcm");
            if (dicomFiles.Length <= minDicomFileCount)
            {
                continue;
            }

            // A patient ID and modality read from one file beat a raw series UID as the label a
            // human picks a series by; the UID itself stays available in the folder name.
            string? patientId = null;
            string? modality = null;
            try
            {
                var metadata = DicomMetadataMapper.FromDicomObject(DICOMObject.Read(dicomFiles[0]));
                patientId = metadata.PatientID;
                modality = metadata.Modality;
            }
            catch (Exception)
            {
                // A malformed first file leaves the row unlabelled, not the whole list broken.
            }

            var name = new DirectoryInfo(dir).Name;
            items.Add(new DicomItem(dir, name, modality ?? "Folder", dicomFiles.Length, patientId, modality));
        }

        return items.ToArray();
    }
}
