using DeepBridge.Dicom.Models;

namespace DeepBridge.Dicom.Layout;

/// <summary>Acquisition plane, from the normal to the slice (cross product of the row and
/// column axes of ImageOrientationPatient).</summary>
public enum AcquisitionPlane
{
    /// <summary>Tag missing: cannot be determined.</summary>
    Unknown,
    Axial,
    Sagittal,
    Coronal,
    Oblique,
}

/// <summary>Pure geometry for the position gauge: where the current slice and the analysed
/// range sit along the series, head up whatever the acquisition direction.</summary>
public static class SliceLocator
{
    /// <summary>Normalised positions, 0 at the head and 1 at the feet.</summary>
    public readonly record struct SlicePosition(double MarkerFromHead, double RangeStartFromHead, double RangeEndFromHead);

    public static SlicePosition Compute(
        int currentSlice, int minSlice, int maxSlice, int slicesCount, bool? indexIncreasesTowardHead)
    {
        if (slicesCount <= 1)
        {
            return new SlicePosition(0, 0, 0);
        }

        // Unknown direction defaults to head-ward: the most frequent convention in the dataset,
        // and the gauge is about magnitude, not precision.
        bool towardHead = indexIncreasesTowardHead ?? true;

        double FromHead(int index)
        {
            double normalized = Math.Clamp(index, 0, slicesCount - 1) / (double)(slicesCount - 1);
            return towardHead ? 1 - normalized : normalized;
        }

        double marker = FromHead(currentSlice);
        double a = FromHead(minSlice);
        double b = FromHead(maxSlice);
        return new SlicePosition(marker, Math.Min(a, b), Math.Max(a, b));
    }

    /// <summary>
    /// True if an increasing slice index moves towards the head, null if the geometry is missing
    /// on either end slice. In DICOM patient space (LPS), ImagePositionPatient[2] is directly
    /// the superior coordinate.
    /// </summary>
    public static bool? IndexIncreasesTowardHead(DicomMetadata first, DicomMetadata last)
    {
        if (first.ImagePositionPatient is not { Length: 3 } firstPosition
            || last.ImagePositionPatient is not { Length: 3 } lastPosition)
        {
            return null;
        }

        return lastPosition[2] > firstPosition[2];
    }

    public static AcquisitionPlane DeterminePlane(DicomMetadata slice)
    {
        if (slice.ImageOrientationPatient is not { Length: 6 } orientation)
        {
            return AcquisitionPlane.Unknown;
        }

        double[] row = orientation[..3];
        double[] column = orientation[3..];

        double normalLeft = (row[1] * column[2]) - (row[2] * column[1]);
        double normalPosterior = (row[2] * column[0]) - (row[0] * column[2]);
        double normalSuperior = (row[0] * column[1]) - (row[1] * column[0]);

        double left = Math.Abs(normalLeft);
        double posterior = Math.Abs(normalPosterior);
        double superior = Math.Abs(normalSuperior);

        // A squarely transverse/sagittal/coronal acquisition has its normal almost entirely on
        // one patient axis; below that, the slice is oblique.
        const double dominanceThreshold = 0.8;
        if (superior >= dominanceThreshold)
        {
            return AcquisitionPlane.Axial;
        }

        if (left >= dominanceThreshold)
        {
            return AcquisitionPlane.Sagittal;
        }

        if (posterior >= dominanceThreshold)
        {
            return AcquisitionPlane.Coronal;
        }

        return AcquisitionPlane.Oblique;
    }
}
