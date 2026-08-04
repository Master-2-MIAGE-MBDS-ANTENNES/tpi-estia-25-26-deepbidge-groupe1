using DeepBridge.DicomCore.Models;
using EvilDICOM.Core;

namespace DeepBridge.DicomCore.Reading;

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

    // Separee de ReadAllDicomFiles pour rester testable sans fichier DICOM reel (pure, prend des
    // DicomMetadata deja mappes). Valide que toutes les coupes appartiennent a la meme serie
    // (Series, deja mappe depuis SeriesNumber) puis trie par position physique.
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

    // Ignore les dossiers avec peu de fichiers .dcm (ex. dossiers de rapport/annexes) : une vraie
    // serie DICOM cervicale compte typiquement plusieurs dizaines de coupes.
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

            items.Add(new DicomItem(dir, new DirectoryInfo(dir).Name, "Folder", dicomFiles.Length));
        }

        return items.ToArray();
    }
}
