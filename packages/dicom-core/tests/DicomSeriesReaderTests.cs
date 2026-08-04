using DeepBridge.DicomCore.Models;
using DeepBridge.DicomCore.Reading;

namespace DeepBridge.DicomCore.Tests;

public class DicomSeriesReaderTests
{
    private static DicomMetadata Slice(int series, double sliceLocation) =>
        new() { Series = series, SliceLocation = sliceLocation };

    public class OrderAsValidatedSeriesTests
    {
        [Fact]
        public void ReturnsOneEntryPerInput_IncludingTheFirstSlice()
        {
            // Regression : ReadAllDicomFiles ne lisait auparavant que dicomFiles[0] pour valider le
            // numero de serie, puis excluait cette coupe du tableau retourne via Skip(1) — N fichiers
            // produisaient N-1 metadonnees. La coupe 0 doit etre presente dans le resultat.
            var slices = new[] { Slice(1, 30), Slice(1, 10), Slice(1, 20) };

            var result = DicomSeriesReader.OrderAsValidatedSeries(slices);

            Assert.Equal(3, result.Length);
        }

        [Fact]
        public void OrdersByPhysicalSliceLocation()
        {
            var slices = new[] { Slice(1, 30), Slice(1, 10), Slice(1, 20) };

            var result = DicomSeriesReader.OrderAsValidatedSeries(slices);

            Assert.Equal([10, 20, 30], result.Select(s => s.SliceLocation));
        }

        [Fact]
        public void ThrowsWhenSlicesBelongToDifferentSeries()
        {
            var slices = new[] { Slice(1, 10), Slice(2, 20) };

            Assert.Throws<InvalidOperationException>(() => DicomSeriesReader.OrderAsValidatedSeries(slices));
        }

        [Fact]
        public void ReturnsEmptyArray_WhenNoSlicesGiven()
        {
            var result = DicomSeriesReader.OrderAsValidatedSeries([]);

            Assert.Empty(result);
        }
    }

    public class ListDicomFoldersTests
    {
        [Fact]
        public void IncludesOnlyFoldersAboveTheMinimumFileCount()
        {
            var root = Directory.CreateTempSubdirectory("dicom-series-reader-tests-");
            try
            {
                CreateFolderWithDicomFiles(root.FullName, "series-large", fileCount: 15);
                CreateFolderWithDicomFiles(root.FullName, "series-small", fileCount: 3);

                var result = DicomSeriesReader.ListDicomFolders(root.FullName, minDicomFileCount: 10);

                var item = Assert.Single(result);
                Assert.Equal("series-large", item.Name);
                Assert.Equal(15, item.FileCount);
            }
            finally
            {
                root.Delete(recursive: true);
            }
        }

        private static void CreateFolderWithDicomFiles(string root, string name, int fileCount)
        {
            var dir = Path.Combine(root, name);
            Directory.CreateDirectory(dir);
            for (int i = 0; i < fileCount; i++)
            {
                File.WriteAllText(Path.Combine(dir, $"slice{i}.dcm"), "");
            }
        }
    }
}
