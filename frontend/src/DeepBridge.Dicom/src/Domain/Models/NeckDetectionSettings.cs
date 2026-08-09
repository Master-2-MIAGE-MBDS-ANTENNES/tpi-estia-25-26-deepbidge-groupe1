namespace DeepBridge.Dicom.Domain.Models;

// Thresholds of the empty-pixel-ratio heuristic (Neck/NeckDetectionService).
// Defaults calibrated on the CHU Nice dataset — 42 annotated series to choose them,
// 24 disjoint ones to check them. See HISTORY.md (2026-08-07, O1) for the measurement
// and its limits before changing any of these.
public record NeckDetectionSettings
{
    // Fraction of the series searched on each side of the middle slice. The cervical
    // region is never at the very top (skull) or bottom (thorax) of the acquisition.
    public double SearchRangeFraction { get; init; } = 0.25;

    // A slice stays in the neck range while its empty ratio holds above this fraction
    // of the peak ratio. Lower = wider range kept.
    public double BoundaryRatioOfPeak { get; init; } = 0.90;

    // Windowed grayscale value under which a pixel counts as air.
    public byte AirIntensityThreshold { get; init; } = 40;

    // Slices kept on each side of the detected range, clamped to the searched window.
    // Without it the range stops a couple of centimetres short of the carotid
    // bifurcation in ~1 series out of 8: cropping it away costs far more than sending
    // a few hundred extra slices.
    // ponytail: counted in slices, not millimetres, because every series in the dataset
    // is 0.625 mm thick — convert via SliceThickness once a second protocol shows up.
    public int MarginSlices { get; init; } = 60;

    public static NeckDetectionSettings Default { get; } = new();
}
