using DeepBridge.Dicom.Models;
using DeepBridge.Desktop.Infrastructure.Reading;

namespace DeepBridge.Dicom.Tests;

public class DicomSeriesReaderTests
{
    private static DicomMetadata Slice(int series, double sliceLocation) =>
        new() { Series = series, SliceLocation = sliceLocation };

    public class OrderAsValidatedSeriesTests
    {
        [Fact]
        public void ReturnsOneEntryPerInput_IncludingTheFirstSlice()
        {
            // Regression: Skip(1) used to drop slice 0 after reading it for series
            // validation, so N files yielded N-1 slices.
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

        // The fixture's .dcm files are empty text, not real DICOM: reading their header for the
        // patient label must fail quietly, not take the whole folder listing down with it.
        [Fact]
        public void UnreadableHeader_LeavesThePatientIdNull_AndFallsBackToTheFolderName()
        {
            var root = Directory.CreateTempSubdirectory("dicom-series-reader-tests-");
            try
            {
                CreateFolderWithDicomFiles(root.FullName, "series-large", fileCount: 15);

                var item = Assert.Single(DicomSeriesReader.ListDicomFolders(root.FullName, minDicomFileCount: 10));

                Assert.Null(item.PatientId);
                Assert.Equal("series-large", item.DisplayLabel);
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
