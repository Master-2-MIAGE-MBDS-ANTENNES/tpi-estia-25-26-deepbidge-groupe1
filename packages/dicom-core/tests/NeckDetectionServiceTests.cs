using DeepBridge.DicomCore.Models;
using DeepBridge.DicomCore.Neck;

namespace DeepBridge.DicomCore.Tests;

public class NeckDetectionServiceTests
{
    private const int WindowWidth = 400;
    private const int WindowCenter = 40;

    // hounsfield = raw - 1024 (convention CT standard). "Air" tombe sous la fenetre (intensite 0,
    // "vide"). "Tissu" tombe au-dessus (intensite 255, "plein"). Cf. DicomWindowRendererTests pour
    // le detail du calcul de fenetrage.
    private const ushort AirRawValue = 0;
    private const ushort TissueRawValue = 1300;

    private static DicomMetadata CreateSlice(bool isAir, int rows = 2, int columns = 2)
    {
        ushort rawValue = isAir ? AirRawValue : TissueRawValue;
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
        // 10 coupes : tissu (0-2), air/cou (3-6), tissu (7-9).
        bool[] isAirBySlice = [false, false, false, true, true, true, true, false, false, false];
        var dicoms = isAirBySlice.Select(isAir => CreateSlice(isAir)).ToArray();

        var result = await NeckDetectionService.DetectNeckAsync(dicoms, WindowWidth, WindowCenter);

        Assert.Equal(3, result.BestSlice);
        Assert.Equal(3, result.NeckTop);
        Assert.Equal(6, result.NeckBottom);
    }

    [Fact]
    public async Task DetectNeckAsync_ReportsProgress_ForEachSearchedSlice()
    {
        bool[] isAirBySlice = [false, false, false, true, true, true, true, false, false, false];
        var dicoms = isAirBySlice.Select(isAir => CreateSlice(isAir)).ToArray();
        var progress = new SynchronousProgress<(int current, int total)>();

        await NeckDetectionService.DetectNeckAsync(dicoms, WindowWidth, WindowCenter, progress);

        Assert.NotEmpty(progress.Reports);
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

    // Progress<T> poste ses rapports via le SynchronizationContext capture, de facon asynchrone :
    // non fiable en test. Ce double invoque Report(...) de facon synchrone et deterministe.
    private sealed class SynchronousProgress<T> : IProgress<T>
    {
        public List<T> Reports { get; } = [];
        public void Report(T value) => Reports.Add(value);
    }
}
