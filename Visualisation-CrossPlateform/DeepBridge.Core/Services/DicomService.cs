using DeepBridge.Core.Models;
using EvilDICOM.Core;
using EvilDICOM.Core.Helpers;

namespace DeepBridge.Core.Services;

public class DicomService
{
    public static DicomFolderSummary GetFolderSummary(string path)
    {
        var dicomFiles = Directory.GetFiles(path, "*.dcm");
        if (dicomFiles.Length == 0)
            throw new FileNotFoundException("No DICOM files found in the directory.");
        var firstDicom = DICOMObject.Read(dicomFiles[0]);
        var metadata = new DicomMetadata(firstDicom);
        var summary = new DicomFolderSummary();
        summary.Path = path;
        summary.DicomFilesCount = dicomFiles.Length;
        summary.FolderSizeMB = dicomFiles.Sum(file => new FileInfo(file).Length) / 1024.0 / 1024.0;
        summary.PatientID = metadata.PatientID;
        summary.PatientName = metadata.PatientName;
        summary.PatientSex = metadata.PatientSex;
        summary.Modality = metadata.Modality;
        summary.Resolution = $"{metadata.Rows} x {metadata.Columns}";
        summary.FirtDicomMetadata = metadata;
        return summary;
    }
    
    public static DicomMetadata[] ReadAllDicomFiles(string path)
    {
        var dicomFiles = Directory.GetFiles(path, "*.dcm");
        Console.WriteLine($"Found {dicomFiles.Length} DICOM files.");

        var firstDicom = DICOMObject.Read(dicomFiles[0]);

        var seriesNumber = firstDicom.FindFirst(TagHelper.SeriesNumber).DData.ToString();

        return dicomFiles.Skip(1)
            .Select(f =>
            {
                var dicomObject = DICOMObject.Read(f);
                var currentSeriesNumber = dicomObject.FindFirst(TagHelper.SeriesNumber).DData.ToString();
                if (currentSeriesNumber != seriesNumber)
                {
                    throw new InvalidOperationException("All DICOM files must be part of the same series.");
                }
                return new DicomMetadata(dicomObject);
            })
            .OrderBy(slice => slice.SliceLocation) // Assuming SeriesTime is a property of DicomMetadata
            .ToArray();
    }
}