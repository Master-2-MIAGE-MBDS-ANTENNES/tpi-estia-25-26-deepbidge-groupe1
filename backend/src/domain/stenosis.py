"""NASCET and ECST stenosis degrees, in millimetres, from lumen areas per slice.

Methods (both reported side by side, never one instead of the other -- for a given
lesion ECST always yields a higher value than NASCET):

- NASCET: North American Symptomatic Carotid Endarterectomy Trial,
  N Engl J Med 1991;325:445-453.
  ``NASCET % = (1 - D_stenosis / D_distal_ICA) x 100``
- ECST: European Carotid Surgery Trial, Lancet 1998;351:1379-1387.
  ``ECST % = (1 - D_stenosis / D_bulb) x 100``

Pure domain module: no IO, no cv2, no numpy. Every length is in millimetres,
converted from pixels through both ``PixelSpacing`` (0028,0030) components.
"""

import math
from collections.abc import Sequence
from dataclasses import dataclass
from statistics import median
from typing import Final

METHOD: Final = "nascet_ecst_lumen_equivalent_diameter_v2"

MIN_LUMEN_AREA_MM2 = 0.5
"""Below this a contour is segmentation noise, not a carotid lumen (~0.8 mm across).

In **mm2**, not pixels. Expressed in px2 this floor meant whatever the grid happened to be:
2x2 px is 0.49 mm2 on the cervical crop the client sends, but 9.7 mm2 -- a 3.5 mm lumen --
once a whole slice is squeezed onto the same 256 grid. At that scale it deleted every lesion
past roughly 60% NASCET, which is to say every lesion worth finding. Measured against the
operative registry: restoring those slices took the studies reaching the surgical threshold
from 0/7 to 2/7.

Kept far below any measurable lesion on purpose: a tight stenosis *is* a very small lumen,
and a floor is the easiest way to delete the lesions being looked for.
"""

MAX_LUMEN_DIAMETER_MM = 14.0
"""Above this the contour is not a carotid: jugular vein, trachea or muscle.

Deliberately far above the 4-7 mm of an internal carotid, because the measurement needs the
**bulb** -- the widest part of the vessel, 10-12 mm -- as its reference calibre. A tighter
bound would delete that reference and with it the ECST.
"""

MIN_REFERENCE_SLICES = 3
"""Slices needed in a reference segment (distal, bulb) for full confidence."""


class StenosisMeasurementError(Exception):
    """A stenosis degree cannot be computed. Never degrades into a 0.0 result."""

    def __init__(self, code: str, message: str) -> None:
        super().__init__(message)
        self.code = code
        self.message = message


@dataclass(frozen=True)
class SideMeasurement:
    """Stenosis degrees for one carotid, with the diameters they come from."""

    nascet_percent: float
    ecst_percent: float
    d_stenosis_mm: float
    d_distal_mm: float
    d_bulb_mm: float
    stenosis_slice_index: int
    slices_measured: int
    confidence: float


def lumen_diameters_mm(areas_px2: Sequence[float], pixel_spacing_mm: tuple[float, float]) -> list[float]:
    """Per-slice lumen diameter in mm, 0.0 where nothing measurable was segmented.

    A contour wider than MAX_LUMEN_DIAMETER_MM reads 0.0 as well: it is another structure,
    and measuring it would be worse than not measuring that slice.

    Raises:
        StenosisMeasurementError: PixelSpacing missing or non-positive. There is no
            fallback on pixels: a length without a scale is not a measurement.
    """
    row_mm, column_mm = pixel_spacing_mm
    if row_mm <= 0.0 or column_mm <= 0.0:
        raise StenosisMeasurementError(
            "PIXEL_SPACING_INVALID",
            "PixelSpacing (0028,0030) absent ou non positif : mesure en mm impossible.",
        )

    pixel_area_mm2 = row_mm * column_mm

    def diameter(area: float) -> float:
        # ponytail: equivalent-circle diameter from the lumen area, both spacings applied.
        # Measured against the registry, the minimal luminal diameter (distance transform)
        # gains nothing here -- it shrinks the reference calibres as much as the lesion.
        if area * pixel_area_mm2 < MIN_LUMEN_AREA_MM2:
            return 0.0
        millimetres = 2.0 * math.sqrt(area * pixel_area_mm2 / math.pi)
        return millimetres if millimetres <= MAX_LUMEN_DIAMETER_MM else 0.0

    return [diameter(area) for area in areas_px2]


def corroborated(diameters: Sequence[float]) -> list[float]:
    """Measurements with no measurable neighbour dropped: a carotid is a tube.

    A lumen present on one slice and absent from both sides is not a vessel, it is a blob
    the segmentation put somewhere. It matters more than it looks: the lesion is the
    *smallest* measurable lumen of the series, so a single stray contour anywhere becomes
    the reported stenosis.

    Values are never rewritten, only dropped -- smoothing the profile would blunt a short
    lesion, which is the one thing this must not do. A slice with no neighbour at all (a
    one-slice series) is kept: there is nothing to corroborate against.
    """
    kept = list(diameters)
    for index, value in enumerate(diameters):
        if value <= 0.0:
            continue
        neighbours = [diameters[i] for i in (index - 1, index + 1) if 0 <= i < len(diameters)]
        if neighbours and not any(neighbour > 0.0 for neighbour in neighbours):
            kept[index] = 0.0
    return kept


def measure_stenosis(areas_px2: Sequence[float], pixel_spacing_mm: tuple[float, float]) -> SideMeasurement:
    """NASCET and ECST for one carotid, from its lumen area on each slice.

    Contours too wide to be a carotid, and lumens no neighbouring slice corroborates, are
    dropped before anything is measured -- both would otherwise land straight in the
    reported degree.

    Slices are in acquisition order; the lesion is the smallest measurable lumen and
    the two reference calibres are read on either side of it. Which side is the bulb
    is not assumed from slice orientation: the carotid bulb is the widest part of the
    vessel, so the segment with the larger median calibre is the bulb side and the
    other is the distal internal carotid. This also guarantees ECST >= NASCET.

    ``confidence`` is the fraction of slices with a measurable lumen, damped by how
    far each reference segment falls short of MIN_REFERENCE_SLICES.

    Raises:
        StenosisMeasurementError: PixelSpacing unusable, nothing segmented, or a
            reference calibre missing on one side of the lesion.
    """
    diameters = corroborated(lumen_diameters_mm(areas_px2, pixel_spacing_mm))
    measured = [d for d in diameters if d > 0.0]
    if not measured:
        raise StenosisMeasurementError(
            "LUMEN_NOT_SEGMENTED",
            "Aucune lumiere carotidienne mesurable sur cette serie.",
        )

    d_stenosis = min(measured)
    lesion_index = diameters.index(d_stenosis)
    before = [d for d in diameters[:lesion_index] if d > 0.0]
    after = [d for d in diameters[lesion_index + 1 :] if d > 0.0]
    if not before or not after:
        raise StenosisMeasurementError(
            "REFERENCE_CALIBRE_MISSING",
            "Lumiere minimale en bord de serie : pas de calibre de reference de part "
            "et d'autre de la lesion (elargir le cadrage cervical).",
        )

    bulb_segment, distal_segment = (before, after) if median(before) >= median(after) else (after, before)
    d_bulb = max(bulb_segment)
    d_distal = median(distal_segment)

    coverage = len(measured) / len(diameters)
    reference_depth = min(1.0, len(before) / MIN_REFERENCE_SLICES) * min(
        1.0, len(after) / MIN_REFERENCE_SLICES
    )

    return SideMeasurement(
        nascet_percent=round(max(0.0, (1.0 - d_stenosis / d_distal) * 100.0), 2),
        ecst_percent=round(max(0.0, (1.0 - d_stenosis / d_bulb) * 100.0), 2),
        d_stenosis_mm=round(d_stenosis, 3),
        d_distal_mm=round(d_distal, 3),
        d_bulb_mm=round(d_bulb, 3),
        stenosis_slice_index=lesion_index,
        slices_measured=len(measured),
        confidence=round(coverage * reference_depth, 3),
    )
