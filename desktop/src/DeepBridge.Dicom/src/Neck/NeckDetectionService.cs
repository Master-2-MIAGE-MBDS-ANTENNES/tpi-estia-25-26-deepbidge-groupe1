using DeepBridge.Dicom.Imaging;
using DeepBridge.Dicom.Models;

namespace DeepBridge.Dicom.Neck;

public class NeckDetectionService
{
    public static async Task<NeckDetectionResult> DetectNeckAsync(
        DicomMetadata[] dicoms,
        int windowWidthValue,
        int windowCenterValue,
        NeckDetectionSettings? settings = null,
        IProgress<(int current, int total)>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (dicoms.Length == 0)
        {
            throw new ArgumentException("dicoms must not be empty.", nameof(dicoms));
        }

        settings ??= NeckDetectionSettings.Default;

        var (centerSlice, startSlice, endSlice) = SearchWindow(dicoms.Length, settings.SearchRangeFraction);

        var sliceEmptyRatios = new Dictionary<int, double>();

        for (int i = startSlice; i <= endSlice; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var sliceData = DicomWindowRenderer.ConvertToGrayscaleBytes(dicoms[i], windowWidthValue, windowCenterValue);
            sliceEmptyRatios[i] = CalculateEmptyRatio(sliceData, settings.AirIntensityThreshold);

            progress?.Report((i - startSlice, endSlice - startSlice));
            await Task.Yield();
        }

        return SelectNeckRange(sliceEmptyRatios, centerSlice, settings.BoundaryRatioOfPeak, settings.MarginSlices);
    }

    // Slices searched around the middle of the series. Public so calibration searches the
    // same window as the viewer instead of a copy of this arithmetic.
    // A negative fraction would leave the ratio map empty, hence the floor at 0.
    public static (int Center, int Start, int End) SearchWindow(int totalSlices, double searchRangeFraction)
    {
        int center = totalSlices / 2;
        int range = Math.Max(0, (int)(totalSlices * searchRangeFraction));
        return (center, Math.Max(0, center - range), Math.Min(totalSlices - 1, center + range));
    }

    // Split from DetectNeckAsync so calibration can replay a cached ratio curve through
    // the real selection logic, instead of re-reading the whole series per parameter set.
    // Keys must be contiguous. fallbackSlice is kept when every ratio is zero.
    public static NeckDetectionResult SelectNeckRange(
        Dictionary<int, double> sliceEmptyRatios,
        int fallbackSlice,
        double boundaryRatioOfPeak,
        int marginSlices = 0)
    {
        if (sliceEmptyRatios.Count == 0)
        {
            throw new ArgumentException("sliceEmptyRatios must not be empty.", nameof(sliceEmptyRatios));
        }

        int startSlice = sliceEmptyRatios.Keys.Min();
        int endSlice = sliceEmptyRatios.Keys.Max();

        int bestSlice = fallbackSlice;
        double maxEmptyRatio = 0;

        for (int i = startSlice; i <= endSlice; i++)
        {
            if (sliceEmptyRatios[i] > maxEmptyRatio)
            {
                maxEmptyRatio = sliceEmptyRatios[i];
                bestSlice = i;
            }
        }

        double threshold = maxEmptyRatio * boundaryRatioOfPeak;
        int neckTop = FindBoundary(sliceEmptyRatios, bestSlice, startSlice, -1, threshold);
        int neckBottom = FindBoundary(sliceEmptyRatios, bestSlice, endSlice, +1, threshold);
        marginSlices = Math.Max(0, marginSlices);

        return new NeckDetectionResult
        {
            NeckTop = Math.Max(startSlice, neckTop - marginSlices),
            BestSlice = bestSlice,
            NeckBottom = Math.Min(endSlice, neckBottom + marginSlices),
            SliceRatios = sliceEmptyRatios
        };
    }

    private static int FindBoundary(Dictionary<int, double> ratios, int start, int limit, int step, double threshold)
    {
        int pos = start;
        for (int i = start; step > 0 ? i <= limit : i >= limit; i += step)
        {
            if (ratios[i] < threshold)
            {
                pos = step > 0 ? i - 1 : i + 1;
                break;
            }
        }
        return pos;
    }

    private static double CalculateEmptyRatio(byte[] sliceData, byte airIntensityThreshold)
    {
        int emptyPixels = 0;
        foreach (var b in sliceData)
        {
            if (b < airIntensityThreshold)
            {
                emptyPixels++;
            }
        }
        return (double)emptyPixels / sliceData.Length;
    }
}
