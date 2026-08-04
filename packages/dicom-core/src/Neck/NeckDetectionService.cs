using DeepBridge.DicomCore.Imaging;
using DeepBridge.DicomCore.Models;

namespace DeepBridge.DicomCore.Neck;

public class NeckDetectionService
{
    public static async Task<NeckDetectionResult> DetectNeckAsync(DicomMetadata[] dicoms, int windowWidthValue, int windowCenterValue, IProgress<(int current, int total)>? progress = null, CancellationToken cancellationToken = default)
    {
        int totalSlices = dicoms.Length;
        int centerSlice = totalSlices / 2;
        int searchRange = (int)(totalSlices * 0.35);
        int startSlice = Math.Max(0, centerSlice - searchRange);
        int endSlice = Math.Min(totalSlices - 1, centerSlice + searchRange);

        var sliceEmptyRatios = new Dictionary<int, double>();
        int bestSlice = centerSlice;
        double maxEmptyRatio = 0;

        for (int i = startSlice; i <= endSlice; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var sliceData = DicomWindowRenderer.ConvertToGrayscaleBytes(dicoms[i], windowWidthValue, windowCenterValue);

            double emptyRatio = CalculateEmptyRatio(sliceData);
            sliceEmptyRatios[i] = emptyRatio;

            if (emptyRatio > maxEmptyRatio)
            {
                maxEmptyRatio = emptyRatio;
                bestSlice = i;
            }

            progress?.Report((i - startSlice, endSlice - startSlice));
            await Task.Yield();
        }

        double threshold = maxEmptyRatio * 0.9;
        int neckTop = FindBoundary(sliceEmptyRatios, bestSlice, startSlice, -1, threshold);
        int neckBottom = FindBoundary(sliceEmptyRatios, bestSlice, endSlice, +1, threshold);

        return new NeckDetectionResult
        {
            NeckTop = neckTop,
            BestSlice = bestSlice,
            NeckBottom = neckBottom,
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

    private static double CalculateEmptyRatio(byte[] sliceData)
    {
        int emptyPixels = 0;
        foreach (var b in sliceData)
        {
            if (b < 10)
            {
                emptyPixels++;
            }
        }
        return (double)emptyPixels / sliceData.Length;
    }
}
