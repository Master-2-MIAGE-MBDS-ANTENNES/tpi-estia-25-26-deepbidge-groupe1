using DeepBridge.Dicom.Models;
using DeepBridge.Dicom.Neck;

namespace DeepBridge.Dicom.Tests;

public class NeckDetectionServiceTests
{
    private const int WindowWidth = 400;
    private const int WindowCenter = 40;

    // hounsfield = raw - 1024. Air falls below the window (0, "empty"),
    // tissue above it (255, "full"). See DicomWindowRendererTests for the math.
    private const ushort AirRawValue = 0;
    private const ushort TissueRawValue = 1300;

    // Renders to mid-gray (~128) under the window above, so it is neither air nor tissue
    // for the default threshold.
    private const ushort MidGrayRawValue = 1065;

    private static DicomMetadata CreateSlice(bool isAir, int rows = 2, int columns = 2) =>
        CreateSlice(isAir ? AirRawValue : TissueRawValue, rows, columns);

    private static DicomMetadata CreateSlice(ushort rawValue, int rows = 2, int columns = 2)
    {
        var pixelData = new List<byte>(rows * columns * 2);
        for (int i = 0; i < rows * columns; i++)
        {
            pixelData.Add((byte)(rawValue & 0xFF));
            pixelData.Add((byte)((rawValue >> 8) & 0xFF));
        }

        return new DicomMetadata
        {
            Rows = rows,
            Columns = columns,
            BitsAllocated = 16,
            BitsStored = 16,
            PixelRepresentation = 0,
            RescaleSlope = 1,
            RescaleIntercept = -1024,
            PixelData = pixelData,
        };
    }

    [Fact]
    public async Task DetectNeckAsync_FindsAirPocket_BetweenTissueSlices()
    {
        // 10 slices: tissue (0-2), air/neck (3-6), tissue (7-9).
        bool[] isAirBySlice = [false, false, false, true, true, true, true, false, false, false];
        var dicoms = isAirBySlice.Select(isAir => CreateSlice(isAir)).ToArray();

        // Margin off: this test pins where the ratio curve puts the boundary, which the
        // calibrated margin would otherwise widen to the whole searched window.
        var settings = new NeckDetectionSettings { MarginSlices = 0 };

        var result = await NeckDetectionService.DetectNeckAsync(dicoms, WindowWidth, WindowCenter, settings);

        Assert.Equal(3, result.BestSlice);
        Assert.Equal(3, result.NeckTop);
        Assert.Equal(6, result.NeckBottom);
    }

    [Fact]
    public async Task DetectNeckAsync_MarginSlices_WidensTheRange_WithoutLeavingTheSearchedWindow()
    {
        bool[] isAirBySlice = [false, false, false, true, true, true, true, false, false, false];
        var dicoms = isAirBySlice.Select(isAir => CreateSlice(isAir)).ToArray();
        var settings = new NeckDetectionSettings { SearchRangeFraction = 0.35, MarginSlices = 100 };

        var result = await NeckDetectionService.DetectNeckAsync(dicoms, WindowWidth, WindowCenter, settings);

        // Searched window is [2, 8]; a 100-slice margin cannot reach past it.
        Assert.Equal(2, result.NeckTop);
        Assert.Equal(8, result.NeckBottom);
    }

    // Canary: these numbers are a measurement, not a preference. Changing one means
    // re-running tools/neck-validation.cs and recording the new calibration.
    [Fact]
    public void Defaults_MatchTheCalibrationRecordedInHistory()
    {
        var settings = NeckDetectionSettings.Default;

        Assert.Equal(0.25, settings.SearchRangeFraction);
        Assert.Equal(0.90, settings.BoundaryRatioOfPeak);
        Assert.Equal(40, settings.AirIntensityThreshold);
        Assert.Equal(60, settings.MarginSlices);
    }

    [Fact]
    public async Task DetectNeckAsync_ReportsProgress_ForEachSearchedSlice()
    {
        bool[] isAirBySlice = [false, false, false, true, true, true, true, false, false, false];
        var dicoms = isAirBySlice.Select(isAir => CreateSlice(isAir)).ToArray();
        var progress = new SynchronousProgress<(int current, int total)>();

        await NeckDetectionService.DetectNeckAsync(dicoms, WindowWidth, WindowCenter, progress: progress);

        Assert.NotEmpty(progress.Reports);
    }

    [Fact]
    public async Task DetectNeckAsync_SearchRangeFraction_NarrowsTheSearchedSlices()
    {
        var dicoms = Enumerable.Range(0, 10).Select(_ => CreateSlice(isAir: true)).ToArray();
        var settings = new NeckDetectionSettings { SearchRangeFraction = 0.1 };

        var result = await NeckDetectionService.DetectNeckAsync(dicoms, WindowWidth, WindowCenter, settings);

        // 10 slices, center 5, range 1 -> [4, 6] instead of the default [2, 8].
        Assert.Equal([4, 5, 6], result.SliceRatios.Keys.Order());
    }

    [Fact]
    public async Task DetectNeckAsync_AirIntensityThreshold_DecidesWhatCountsAsEmpty()
    {
        var dicoms = Enumerable.Range(0, 10).Select(_ => CreateSlice(MidGrayRawValue)).ToArray();

        var withDefault = await NeckDetectionService.DetectNeckAsync(dicoms, WindowWidth, WindowCenter);
        var withHigh = await NeckDetectionService.DetectNeckAsync(
            dicoms, WindowWidth, WindowCenter, new NeckDetectionSettings { AirIntensityThreshold = 200 });

        Assert.Equal(0d, withDefault.SliceRatios[withDefault.BestSlice]);
        Assert.Equal(1d, withHigh.SliceRatios[withHigh.BestSlice]);
    }

    [Fact]
    public async Task DetectNeckAsync_Throws_WhenSeriesIsEmpty()
    {
        await Assert.ThrowsAsync<ArgumentException>(
            () => NeckDetectionService.DetectNeckAsync([], WindowWidth, WindowCenter));
    }

    [Fact]
    public void SelectNeckRange_Throws_WhenNoRatioWasComputed()
    {
        // Public entry point used by the calibration tool with a cached curve; an empty one
        // used to throw from Keys.Min().
        Assert.Throws<ArgumentException>(
            () => NeckDetectionService.SelectNeckRange([], fallbackSlice: 0, boundaryRatioOfPeak: 0.5));
    }

    [Fact]
    public async Task DetectNeckAsync_ThrowsOperationCanceled_WhenTokenAlreadyCancelled()
    {
        bool[] isAirBySlice = [false, false, false, true, true, true, true, false, false, false];
        var dicoms = isAirBySlice.Select(isAir => CreateSlice(isAir)).ToArray();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => NeckDetectionService.DetectNeckAsync(dicoms, WindowWidth, WindowCenter, cancellationToken: cts.Token));
    }

    // Progress<T> posts asynchronously via the captured SynchronizationContext,
    // which is unreliable in tests. This double reports synchronously.
    private sealed class SynchronousProgress<T> : IProgress<T>
    {
        public List<T> Reports { get; } = [];
        public void Report(T value) => Reports.Add(value);
    }
}
