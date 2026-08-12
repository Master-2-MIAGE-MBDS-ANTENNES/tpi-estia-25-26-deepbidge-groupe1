"""Dataset access for the offline side: DICOM in, arrays and slice ranges out.

The service never reads DICOM — the client sends PNGs (decision D1). This module is
therefore deliberately outside src/: it exists only for annotation, training and
evaluation, which are the three things that need the raw studies.

Only aggregates and pixels leave this module; study folder names are pseudonymised
identifiers and must never reach stdout or a committed file.
"""

from pathlib import Path
from typing import Any

import numpy as np
import pydicom
from numpy.typing import NDArray

MIN_SLICES = 40
"""Minimum slices for a TSA series to be usable. Same threshold as tools/dataset-linkage.py."""

# NeckDetectionSettings.Default, calibrated on this dataset (HISTORY.md 2026-08-07, O1).
SEARCH_RANGE_FRACTION = 0.25
BOUNDARY_RATIO_OF_PEAK = 0.90
AIR_INTENSITY_THRESHOLD = 40
MARGIN_SLICES = 60


def find_tsa_series(study_dir: Path) -> Path | None:
    """The carotid series of a study: SeriesDescription starting with TSA, >= MIN_SLICES."""
    for series in (x for sub in study_dir.iterdir() if sub.is_dir() for x in sub.iterdir() if x.is_dir()):
        first = next(series.glob("*.dcm"), None)
        if first is None:
            continue
        ds = pydicom.dcmread(first, stop_before_pixels=True, force=True)
        if str(getattr(ds, "SeriesDescription", "")).upper().startswith("TSA"):
            if sum(1 for _ in series.glob("*.dcm")) >= MIN_SLICES:
                return series
    return None


def sorted_slices(series: Path) -> list[Path]:
    """Slices in acquisition order, by z position and InstanceNumber as fallback."""

    def key(path: Path) -> tuple[float, float]:
        ds = pydicom.dcmread(path, stop_before_pixels=True, force=True)
        position = getattr(ds, "ImagePositionPatient", None)
        z = float(position[2]) if position else 0.0
        return (z, float(getattr(ds, "InstanceNumber", 0) or 0))

    return sorted(series.glob("*.dcm"), key=key)


def hounsfield(ds: pydicom.Dataset) -> NDArray[Any]:
    """Slice in Hounsfield units. Densities are what identifies a contrast-filled lumen."""
    pixels = ds.pixel_array.astype(np.float32)
    return pixels * float(getattr(ds, "RescaleSlope", 1.0)) + float(getattr(ds, "RescaleIntercept", 0.0))


def window_to_uint8(ds: pydicom.Dataset, width: int, center: int) -> NDArray[Any]:
    """HU to 8-bit grayscale, mirroring desktop DicomWindowRenderer."""
    scaled = ((hounsfield(ds) - (center - 0.5)) / (width - 1) + 0.5) * 255.0
    # clip replaces the renderer's two explicit branches: same result, under one grey level apart.
    return np.clip(scaled, 0, 255).astype(np.uint8)


def select_neck_range(ratios: dict[int, float], fallback: int) -> tuple[int, int]:
    """Cervical range from a curve of air-pixel ratios, ported from SelectNeckRange.

    Split from the pixel reading for the same reason the C# splits it: the selection
    is what can go wrong, and it replays on a synthetic curve without a DICOM series.
    """
    first, last = min(ratios), max(ratios)
    peak = max(ratios.values(), default=0.0)
    best = max(ratios, key=lambda i: ratios[i]) if peak else fallback
    threshold = peak * BOUNDARY_RATIO_OF_PEAK

    top, bottom = best, best
    for index in range(best, first - 1, -1):
        if ratios[index] < threshold:
            top = index + 1
            break
    for index in range(best, last + 1):
        if ratios[index] < threshold:
            bottom = index - 1
            break

    return max(first, top - MARGIN_SLICES), min(last, bottom + MARGIN_SLICES)


def detect_neck_range(slices: list[Path], width: int, center: int) -> tuple[int, int]:
    """Cervical range of a series, ported from desktop NeckDetectionService.

    The neck is the narrowest part between skull and shoulders, so the share of air
    pixels peaks there; the range holds while that share stays near its peak.
    """
    centre = len(slices) // 2
    span = max(0, int(len(slices) * SEARCH_RANGE_FRACTION))
    first, last = max(0, centre - span), min(len(slices) - 1, centre + span)

    ratios = {}
    for index in range(first, last + 1):
        ds = pydicom.dcmread(slices[index], force=True)
        ratios[index] = float((window_to_uint8(ds, width, center) < AIR_INTENSITY_THRESHOLD).mean())

    return select_neck_range(ratios, centre)
