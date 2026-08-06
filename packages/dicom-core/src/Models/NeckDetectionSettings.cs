namespace DeepBridge.DicomCore.Models;

// Thresholds of the empty-pixel-ratio heuristic (Neck/NeckDetectionService).
// The defaults are the values the heuristic has always shipped with — never calibrated
// on clinical data. See HISTORY.md (2026-08-07, O1) before trusting them.
public record NeckDetectionSettings
{
    // Fraction of the series searched on each side of the middle slice. The cervical
    // region is never at the very top (skull) or bottom (thorax) of the acquisition.
    public double SearchRangeFraction { get; init; } = 0.35;

    // A slice stays in the neck range while its empty ratio holds above this fraction
    // of the peak ratio. Lower = wider range kept.
    public double BoundaryRatioOfPeak { get; init; } = 0.9;

    // Windowed grayscale value under which a pixel counts as air.
    public byte AirIntensityThreshold { get; init; } = 10;

    public static NeckDetectionSettings Default { get; } = new();
}
