"""Builds carotid lumen masks by seeded propagation: two clicks per study.

The legacy model is supervised but its annotations are lost (docs/MODEL.md), so
retraining needs a ground truth that does not exist yet. Annotating 138 008 slices by
hand is not an option; annotating two per study is.

A carotid is a tube: its lumen moves little between two 0.625 mm slices. So an operator
marks the two lumens once, on a mid-cervical slice, and the propagation follows each of
them up and down the series -- a few hundred labelled slices for two clicks.

**Propagation stops rather than guesses.** When the tracked component breaks a guard
(area out of anatomical range, area jumping, centroid drifting), that side ends there.
A wrong mask is worse than a missing one: it is exactly what produced the model we are
replacing. Every propagated mask still has to be reviewed -- see review.py.

    backend/.venv/Scripts/python backend/training/annotate.py --study 0
    backend/.venv/Scripts/python backend/training/annotate.py --study 0 --seeds 168,316,347,308
    backend/.venv/Scripts/python backend/training/annotate.py --self-check

Masks land in data/, never in the repository: they derive from patient images.
"""

import argparse
import json
import sys
from dataclasses import asdict, dataclass
from pathlib import Path
from typing import Any

import cv2
import numpy as np
import pydicom
from dicom_series import detect_neck_range, find_tsa_series, hounsfield, sorted_slices, window_to_uint8
from numpy.typing import NDArray

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_DATASET = ROOT / "data" / "dataset_chu_nice_2020_2021" / "scan"
DEFAULT_OUTPUT = ROOT / "data" / "annotations"

DISPLAY_PRESET = (300, 120)
"""Angiographic windowing: what the operator sees while clicking."""

LUMEN_HU = (150.0, 600.0)
"""Contrast-filled lumen density. Below is soft tissue, above is bone and calcified plaque.

Measured on the dataset rather than assumed, and exposed as --lumen-hu: contrast timing
and injection protocol shift these bounds from one centre to the next.
"""

LUMEN_AREA_MM2 = (2.0, 80.0)
"""Plausible lumen cross-section, from a tight stenosis to a wide bulb.

The floor is low on purpose: a severely stenosed lumen is small, and that is precisely
what the product measures. A 5 mm2 floor drops a 2.5 mm lumen -- an 80 % stenosis --
and the tracker then snaps onto a neighbouring vessel instead of stopping.

Swept to 1.0 and 0.5 over 14 studies and **left where it is**: the degrees do not move at all
(19.2 % median either way), and the floor turns out to be load-bearing. The search window is
only 10 px in radius, so a fragment of the pharyngeal wall inside it is compact enough to pass
the shape guard; 2.0 mm2 is what rejects it. The self-check catches this.
"""

MAX_AREA_RATIO = 3.0
"""Area may not triple or drop to a third between adjacent slices: that is a jump to another structure."""

MAX_AREA_GROWTH_TO_SEED = 4.0
"""And it may not grow that far beyond the seed either, however gradually.

A per-step bound alone is not enough: growing 10 % per slice breaks no single step and
still swallows the pharyngeal wall twenty slices later. The bulb is wider than the
internal carotid, so this is loose -- it catches runaway, not anatomy.

**One-directional on purpose.** This guard used to be symmetric, refusing any area under a
quarter of the seed. A quarter of the area is half the diameter, which is NASCET 50 % -- so
the tracker stopped dead at every stenosis worth operating on, and the campaign could not
label one. It showed: over 67 annotated carotids the highest degree reachable was 49.0 %,
against a guard predicting exactly 50, and no study reached the surgical threshold.

Shrinking is not runaway, it is the lesion. What keeps a shrinking track honest is the rest
of the guards -- LUMEN_AREA_MM2's floor, MAX_CENTROID_SHIFT_MM, the aspect and fill ratios --
which a jump onto another structure breaks and a narrowing carotid does not.
"""

MIN_ASPECT_RATIO = 0.35
"""A lumen is round in cross-section. Below this it is a sliver: a wall, not a vessel."""

MIN_FILL_RATIO = 0.40
"""Share of its bounding box a component fills. A disc fills 0.79, a crescent far less."""

MAX_CENTROID_SHIFT_MM = 3.0
"""A carotid does not move 3 mm laterally in 0.625 mm of z."""

SEARCH_RADIUS_MM = 5.0
"""Where the next slice's lumen is looked for, around the previous centroid.

Kept just above MAX_CENTROID_SHIFT_MM. A wider window puts the jugular vein and the
external carotid inside reach, and the tracker prefers a wrong neighbour to no answer.
"""


@dataclass
class SliceMask:
    """One propagated lumen on one slice."""

    slice_index: int
    side: str
    centre_x: float
    centre_y: float
    area_mm2: float


@dataclass
class StopReason:
    """Why a side stopped propagating. Written to the manifest, never silent."""

    side: str
    direction: str
    slice_index: int
    reason: str


def _is_round(component_stats: NDArray[Any], area_px: float) -> bool:
    """A vessel cross-section is compact; a pharyngeal wall or a palate is a sliver."""
    width = float(component_stats[cv2.CC_STAT_WIDTH])
    height = float(component_stats[cv2.CC_STAT_HEIGHT])
    if width <= 0 or height <= 0:
        return False
    aspect = min(width, height) / max(width, height)
    return aspect >= MIN_ASPECT_RATIO and area_px / (width * height) >= MIN_FILL_RATIO


MIDLINE_DISTANCE_MM = (8.0, 45.0)
"""How far from the midline a carotid sits. Nearer is the airway, further is the jugular chain."""

MAX_PAIR_ASYMMETRY = 2.5
"""Left and right lumens differ in area, but not by this much: beyond it they are not a pair."""

MAX_PAIR_HEIGHT_GAP_MM = 12.0
"""Both carotids cross a given axial slice at nearly the same height."""

BONE_HU = 300.0
"""Above this is bone. Used to locate the vertebral body, not to segment anything."""

MIN_ANTERIOR_MARGIN_MM = 5.0
"""How far in front of the vertebral body a carotid sits.

This is the discriminator symmetry cannot provide. The vertebral arteries run inside
the transverse foramina, level with the vertebral body; the carotids run in soft
tissue well in front of it. Without this the most mirror-like pair in the neck is
always the vertebral arteries -- measured, not assumed.
"""


def vertebral_body_y(hu: NDArray[Any]) -> float | None:
    """Row of the vertebral body: the largest bony mass near the midline."""
    midline = hu.shape[1] / 2.0
    bone = (hu >= BONE_HU).astype(np.uint8)
    count, _, stats, centroids = cv2.connectedComponentsWithStats(bone, 8)

    best = None
    for index in range(1, count):
        cx = float(centroids[index][0])
        if abs(cx - midline) > hu.shape[1] * 0.12:  # the spine is central
            continue
        area = float(stats[index, cv2.CC_STAT_AREA])
        if best is None or area > best[0]:
            best = (area, float(centroids[index][1]))
    return best[1] if best else None


def auto_seeds(
    hu: NDArray[Any], spacing: tuple[float, float], lumen_hu: tuple[float, float]
) -> list[tuple[float, float]] | None:
    """The two carotid lumens found without a click, or None when no pair convinces.

    Anatomy does the work a threshold cannot: the carotids are the one pair of round
    contrast-filled lumens that sits symmetrically about the midline, at a plausible
    distance from it, at the same height. That constraint is what the U-Net lacks.
    """
    row_mm, column_mm = spacing
    pixel_area_mm2 = row_mm * column_mm
    midline = hu.shape[1] / 2.0

    spine_y = vertebral_body_y(hu)
    if spine_y is None:
        return None

    binary = ((hu >= lumen_hu[0]) & (hu <= lumen_hu[1])).astype(np.uint8)
    count, _, stats, centroids = cv2.connectedComponentsWithStats(binary, 8)

    candidates = []
    for index in range(1, count):
        area_px = float(stats[index, cv2.CC_STAT_AREA])
        area_mm2 = area_px * pixel_area_mm2
        if not (LUMEN_AREA_MM2[0] <= area_mm2 <= LUMEN_AREA_MM2[1]):
            continue
        if not _is_round(stats[index], area_px):
            continue
        cx, cy = float(centroids[index][0]), float(centroids[index][1])
        offset_mm = abs(cx - midline) * column_mm
        if not (MIDLINE_DISTANCE_MM[0] <= offset_mm <= MIDLINE_DISTANCE_MM[1]):
            continue
        # Anterior means a smaller row index: the spine sits at the back of the slice.
        if (spine_y - cy) * row_mm < MIN_ANTERIOR_MARGIN_MM:
            continue
        candidates.append((cx, cy, area_mm2))

    best = None
    for left in (c for c in candidates if c[0] < midline):
        for right in (c for c in candidates if c[0] > midline):
            if abs(left[1] - right[1]) * row_mm > MAX_PAIR_HEIGHT_GAP_MM:
                continue
            ratio = max(left[2], right[2]) / min(left[2], right[2])
            if ratio > MAX_PAIR_ASYMMETRY:
                continue
            # Prefer the most mirror-like pair: same offset from the midline, same calibre.
            mirror = abs(abs(left[0] - midline) - abs(right[0] - midline)) * column_mm
            score = mirror + 2.0 * abs(left[1] - right[1]) * row_mm + 4.0 * (ratio - 1.0)
            if best is None or score < best[0]:
                best = (score, [(left[0], left[1]), (right[0], right[1])])

    return best[1] if best else None


def list_candidates(
    hu: NDArray[Any], spacing: tuple[float, float], lumen_hu: tuple[float, float]
) -> list[tuple[float, float, float, float]]:
    """Every plausible lumen as (x, y, area_mm2, median_hu), ordered top-left first.

    The numbered counterpart of the click: an operator without a display -- or over a
    terminal -- reads the rendered sheet and names two numbers with --pick.

    The density is there to tell an artery from a vein. These are arterial-phase
    acquisitions: the carotid is opacified, the internal jugular right beside it is not
    yet, and no amount of shape or symmetry separates the two the way this does.
    """
    row_mm, column_mm = spacing
    binary = ((hu >= lumen_hu[0]) & (hu <= lumen_hu[1])).astype(np.uint8)
    count, labels, stats, centroids = cv2.connectedComponentsWithStats(binary, 8)

    found = []
    for index in range(1, count):
        area_px = float(stats[index, cv2.CC_STAT_AREA])
        area_mm2 = area_px * row_mm * column_mm
        if LUMEN_AREA_MM2[0] <= area_mm2 <= LUMEN_AREA_MM2[1] and _is_round(stats[index], area_px):
            median_hu = float(np.median(hu[labels == index]))
            found.append((float(centroids[index][0]), float(centroids[index][1]), area_mm2, median_hu))
    return sorted(found, key=lambda c: (c[1], c[0]))


def draw_candidates(
    image: NDArray[Any],
    candidates: list[tuple[float, float, float]],
    proposed: list[tuple[float, float]] | None,
) -> NDArray[Any]:
    """The slice with every candidate numbered, and the automatic proposal circled."""
    view = cv2.cvtColor(image, cv2.COLOR_GRAY2BGR)
    for x, y in proposed or []:
        cv2.circle(view, (int(x), int(y)), 11, (0, 200, 255), 1)
    for number, (x, y, *_) in enumerate(candidates, start=1):
        cv2.circle(view, (int(x), int(y)), 7, (0, 0, 255), 1)
        cv2.putText(view, str(number), (int(x) + 9, int(y)), cv2.FONT_HERSHEY_SIMPLEX, 0.34, (0, 255, 255), 1)
    return view


def lumen_component(
    hu: NDArray[Any],
    centre: tuple[float, float],
    spacing: tuple[float, float],
    lumen_hu: tuple[float, float],
) -> tuple[NDArray[Any], tuple[float, float], float] | None:
    """The lumen component nearest `centre`, or None when no candidate holds.

    Returns its mask, its centroid and its area in mm2.
    """
    row_mm, column_mm = spacing
    pixel_area_mm2 = row_mm * column_mm
    radius_px = int(SEARCH_RADIUS_MM / min(row_mm, column_mm))

    x, y = int(round(centre[0])), int(round(centre[1]))
    x0, x1 = max(0, x - radius_px), min(hu.shape[1], x + radius_px + 1)
    y0, y1 = max(0, y - radius_px), min(hu.shape[0], y + radius_px + 1)
    if x0 >= x1 or y0 >= y1:
        return None

    window = hu[y0:y1, x0:x1]
    binary = ((window >= lumen_hu[0]) & (window <= lumen_hu[1])).astype(np.uint8)
    count, labels, stats, centroids = cv2.connectedComponentsWithStats(binary, 8)

    best = None
    for index in range(1, count):
        area_px = float(stats[index, cv2.CC_STAT_AREA])
        area_mm2 = area_px * pixel_area_mm2
        if not (LUMEN_AREA_MM2[0] <= area_mm2 <= LUMEN_AREA_MM2[1]):
            continue
        if not _is_round(stats[index], area_px):
            continue
        cx, cy = float(centroids[index][0]) + x0, float(centroids[index][1]) + y0
        distance_mm = np.hypot((cx - centre[0]) * column_mm, (cy - centre[1]) * row_mm)
        if best is None or distance_mm < best[0]:
            best = (distance_mm, index, (cx, cy), area_mm2)

    if best is None:
        return None

    _, index, centroid, area_mm2 = best
    mask = np.zeros(hu.shape, dtype=np.uint8)
    mask[y0:y1, x0:x1] = (labels == index).astype(np.uint8)
    return mask, centroid, area_mm2


def propagate(
    slices: list[Path],
    start: int,
    seed: tuple[float, float],
    side: str,
    direction: int,
    lumen_hu: tuple[float, float],
) -> tuple[list[tuple[int, NDArray[Any], SliceMask]], StopReason]:
    """Follow one lumen from `start` in one direction until a guard breaks.

    Guards are what keeps the labels trustworthy: an unexplained stop costs a few
    slices, a silent jump onto the jugular vein poisons the training set.
    """
    results: list[tuple[int, NDArray[Any], SliceMask]] = []
    centre = seed
    previous_area: float | None = None
    seed_area: float | None = None
    index = start

    while True:
        index += direction
        if not 0 <= index < len(slices):
            return results, StopReason(side, _name(direction), index, "bord de la serie")

        ds = pydicom.dcmread(slices[index], force=True)
        spacing = (float(ds.PixelSpacing[0]), float(ds.PixelSpacing[1]))
        found = lumen_component(hounsfield(ds), centre, spacing, lumen_hu)
        if found is None:
            return results, StopReason(side, _name(direction), index, "aucune lumiere plausible")

        mask, centroid, area_mm2 = found
        shift_mm = float(
            np.hypot((centroid[0] - centre[0]) * spacing[1], (centroid[1] - centre[1]) * spacing[0])
        )
        if shift_mm > MAX_CENTROID_SHIFT_MM:
            drift = f"centroide deplace de {shift_mm:.1f} mm"
            return results, StopReason(side, _name(direction), index, drift)
        if previous_area is not None:
            ratio = area_mm2 / previous_area
            if not 1 / MAX_AREA_RATIO <= ratio <= MAX_AREA_RATIO:
                return results, StopReason(side, _name(direction), index, f"aire x{ratio:.1f}")
        if seed_area is not None and seed_drift_breaks(area_mm2, seed_area):
            reason = f"aire x{area_mm2 / seed_area:.1f} par rapport a l'amorce"
            return results, StopReason(side, _name(direction), index, reason)

        results.append((index, mask, SliceMask(index, side, centroid[0], centroid[1], area_mm2)))
        centre, previous_area = centroid, area_mm2
        seed_area = seed_area if seed_area is not None else area_mm2


def seed_drift_breaks(area_mm2: float, seed_area_mm2: float) -> bool:
    """Whether the area has drifted far enough from the seed to abandon the track.

    Growth only. Shrinking is what a stenosis does, and stopping there is how the campaign
    ended up unable to label a single lesion above NASCET 50 %.
    """
    return area_mm2 / seed_area_mm2 > MAX_AREA_GROWTH_TO_SEED


def _name(direction: int) -> str:
    # Slices are sorted by increasing z, and z grows towards the head.
    return "vers le bas" if direction < 0 else "vers le haut"


def pick_seeds(
    image: NDArray[Any], proposed: list[tuple[float, float]] | None = None
) -> list[tuple[float, float]]:
    """Confirm the proposed seeds, or click the two carotids to override them.

    The proposal is geometry and geometry cannot tell a carotid from a vertebral
    artery -- the operator can. Entree accepts, a click overrides, echap gives up.
    """
    clicks: list[tuple[float, float]] = []
    display = cv2.cvtColor(image, cv2.COLOR_GRAY2BGR)
    for x, y in proposed or []:
        cv2.circle(display, (int(x), int(y)), 6, (0, 200, 255), 1)

    hint = "Entree accepte la proposition, " if proposed else ""
    window = f"{hint}cliquer la carotide gauche puis la droite (echap annule)"

    def on_mouse(event: int, x: int, y: int, flags: int, param: object) -> None:
        if event == cv2.EVENT_LBUTTONDOWN and len(clicks) < 2:
            clicks.append((float(x), float(y)))
            cv2.circle(display, (x, y), 4, (0, 0, 255), 2)

    cv2.imshow(window, display)
    cv2.setMouseCallback(window, on_mouse)
    while len(clicks) < 2:
        cv2.imshow(window, display)
        key = cv2.waitKey(20)
        if key == 27:
            clicks = []
            break
        if key in (13, 10) and proposed:
            clicks = list(proposed)
            break
    cv2.destroyAllWindows()
    return clicks


def annotate_study(
    study: Path,
    output: Path,
    lumen_hu: tuple[float, float],
    seeds: list[tuple[float, float]] | None,
    seed_slice: int | None = None,
) -> dict[str, Any]:
    """Annotate one study and write its masks and manifest under `output`."""
    series = find_tsa_series(study)
    if series is None:
        raise SystemExit("cette etude ne porte pas de serie TSA exploitable")

    slices = sorted_slices(series)
    top, bottom = detect_neck_range(slices, *DISPLAY_PRESET)
    # Lower third: the common carotid, below the bifurcation, paired with a jugular the
    # arterial phase leaves far less dense. The upper third lands at the skull base, where
    # internal carotid, external branches and vertebrals crowd together -- a study given up
    # as "not designable" there was seeded without hesitation down here.
    start = seed_slice if seed_slice is not None else top + (bottom - top) // 3

    seed_ds = pydicom.dcmread(slices[start], force=True)
    seed_spacing = (float(seed_ds.PixelSpacing[0]), float(seed_ds.PixelSpacing[1]))
    proposed = auto_seeds(hounsfield(seed_ds), seed_spacing, lumen_hu)
    if seeds is None:
        # The proposal is never taken on trust: geometry mistakes the vertebral
        # arteries for the carotids, and only the operator settles that.
        seeds = pick_seeds(window_to_uint8(seed_ds, *DISPLAY_PRESET), proposed)
    if len(seeds) != 2:
        raise SystemExit("il faut deux amorces : carotide gauche puis droite")
    seeds_confirmed = seeds == proposed

    masks_dir = output / "masks"
    masks_dir.mkdir(parents=True, exist_ok=True)

    spacing = (float(seed_ds.PixelSpacing[0]), float(seed_ds.PixelSpacing[1]))
    hu = hounsfield(seed_ds)
    entries: list[SliceMask] = []
    stops: list[StopReason] = []
    written: dict[int, NDArray[Any]] = {}

    for side, seed in zip(("left", "right"), sorted(seeds), strict=True):
        # The seed click lands near the lumen, not on its centroid: snap it first.
        found = lumen_component(hu, seed, spacing, lumen_hu)
        if found is None:
            raise SystemExit(f"aucune lumiere sous l'amorce {side} : recliquer ou elargir --lumen-hu")
        mask, centroid, area_mm2 = found
        _accumulate(written, start, mask)
        entries.append(SliceMask(start, side, centroid[0], centroid[1], area_mm2))

        for direction in (-1, +1):
            propagated, stop = propagate(slices, start, centroid, side, direction, lumen_hu)
            stops.append(stop)
            for index, slice_mask, entry in propagated:
                _accumulate(written, index, slice_mask)
                entries.append(entry)

    for index, mask in written.items():
        cv2.imwrite(str(masks_dir / f"{index:04d}.png"), mask * 255)

    manifest = {
        "series_uid": series.name,
        "slices_total": len(slices),
        "cervical_range": [top, bottom],
        "seed_slice": start,
        "lumen_hu": list(lumen_hu),
        "seeds": [list(s) for s in seeds],
        "seeds_from_proposal": seeds_confirmed,
        "labelled_slices": len(written),
        "masks": [asdict(e) for e in entries],
        "stops": [asdict(s) for s in stops],
        "reviewed": False,
    }
    (output / "manifest.json").write_text(json.dumps(manifest, indent=1), encoding="utf-8")
    return manifest


def _accumulate(written: dict[int, NDArray[Any]], index: int, mask: NDArray[Any]) -> None:
    """Both carotids share one mask per slice, as the model outputs one channel."""
    written[index] = mask if index not in written else np.maximum(written[index], mask)


def synthetic_series(shape: tuple[int, int] = (64, 64), count: int = 20) -> list[NDArray[Any]]:
    """A bright disc drifting one pixel per slice, then vanishing halfway."""
    volume = []
    for index in range(count):
        hu = np.full(shape, -1000.0, dtype=np.float32)
        if index < count // 2:
            cv2.circle(hu, (30 + index, 32), 4, 300.0, -1)
        volume.append(hu)
    return volume


def self_check() -> None:
    """Asserts the tracker follows a lumen and stops instead of jumping. Run with --self-check."""
    spacing = (0.5, 0.5)
    volume = synthetic_series()

    found = lumen_component(volume[0], (30.0, 32.0), spacing, LUMEN_HU)
    assert found is not None
    _, centroid, area_mm2 = found
    assert abs(centroid[0] - 30.0) < 1.0 and abs(centroid[1] - 32.0) < 1.0, centroid
    assert LUMEN_AREA_MM2[0] <= area_mm2 <= LUMEN_AREA_MM2[1], area_mm2

    # The disc is gone past the midpoint: nothing plausible must be returned there.
    assert lumen_component(volume[-1], (40.0, 32.0), spacing, LUMEN_HU) is None

    # Density outside the band is not a lumen, whatever its shape.
    bone = np.full((64, 64), -1000.0, dtype=np.float32)
    cv2.circle(bone, (32, 32), 4, 1200.0, -1)
    assert lumen_component(bone, (32.0, 32.0), spacing, LUMEN_HU) is None

    # A disc far larger than a carotid is rejected on area, not tracked.
    blob = np.full((64, 64), -1000.0, dtype=np.float32)
    cv2.circle(blob, (32, 32), 20, 300.0, -1)
    assert lumen_component(blob, (32.0, 32.0), spacing, LUMEN_HU) is None

    # A crescent of the right density and area is still not a lumen: this is the
    # pharyngeal wall the tracker drifted onto before the shape guard existed.
    arc = np.full((64, 64), -1000.0, dtype=np.float32)
    cv2.ellipse(arc, (32, 32), (14, 14), 0, 200, 340, 300.0, 2)
    assert lumen_component(arc, (32.0, 32.0), spacing, LUMEN_HU) is None

    # Seeding needs a spine to reason about: no bone, no proposal.
    two_vessels = np.full((128, 128), -1000.0, dtype=np.float32)
    cv2.circle(two_vessels, (44, 40), 4, 300.0, -1)
    cv2.circle(two_vessels, (84, 40), 4, 300.0, -1)
    assert auto_seeds(two_vessels, spacing, LUMEN_HU) is None

    # With the spine behind them, the same pair becomes a plausible proposal.
    cv2.circle(two_vessels, (64, 80), 12, 900.0, -1)
    proposed = auto_seeds(two_vessels, spacing, LUMEN_HU)
    assert proposed is not None and len(proposed) == 2, proposed
    assert proposed[0][0] < 64 < proposed[1][0], proposed

    # A pair level with the spine is the vertebral arteries, not the carotids.
    behind = np.full((128, 128), -1000.0, dtype=np.float32)
    cv2.circle(behind, (64, 80), 12, 900.0, -1)
    cv2.circle(behind, (44, 80), 4, 300.0, -1)
    cv2.circle(behind, (84, 80), 4, 300.0, -1)
    assert auto_seeds(behind, spacing, LUMEN_HU) is None

    # The seed-drift guard stops runaway, never a narrowing. A seed of 30 mm2 is a 6.2 mm
    # common carotid; a tenth of that area is a 68 % stenosis, which is the lesion the
    # product exists to find. The symmetric version of this guard stopped there, and capped
    # every annotation of the campaign at NASCET 50 %.
    assert not seed_drift_breaks(3.0, 30.0)  # 68 % stenosis, tracked
    assert not seed_drift_breaks(2.0, 30.0)  # 74 %, at LUMEN_AREA_MM2's own floor
    assert not seed_drift_breaks(100.0, 30.0)  # a bulb is legitimately wider
    assert seed_drift_breaks(150.0, 30.0)  # five times the seed: gone into soft tissue

    print("self-check ok")


def show_candidates(
    study: Path, output: Path, lumen_hu: tuple[float, float], seed_slice: int | None
) -> list[tuple[float, float, float, float]]:
    """Number the lumens of the seed slice, render them, and return them."""
    series = find_tsa_series(study)
    if series is None:
        raise SystemExit("cette etude ne porte pas de serie TSA exploitable")

    slices = sorted_slices(series)
    top, bottom = detect_neck_range(slices, *DISPLAY_PRESET)
    start = seed_slice if seed_slice is not None else top + (bottom - top) // 3

    ds = pydicom.dcmread(slices[start], force=True)
    spacing = (float(ds.PixelSpacing[0]), float(ds.PixelSpacing[1]))
    hu = hounsfield(ds)
    found = list_candidates(hu, spacing, lumen_hu)

    output.mkdir(parents=True, exist_ok=True)
    path = output / "candidates.png"
    cv2.imwrite(
        str(path),
        draw_candidates(window_to_uint8(ds, *DISPLAY_PRESET), found, auto_seeds(hu, spacing, lumen_hu)),
    )

    print(f"coupe d'amorce {start} (plage cervicale {top}-{bottom}), {len(found)} candidats")
    for number, (x, y, area_mm2, median_hu) in enumerate(found, start=1):
        print(f"  {number:2d}: x={x:5.0f} y={y:5.0f} aire={area_mm2:5.1f} mm2  densite={median_hu:4.0f} HU")
    print(f"image : {path}")
    return found


def main() -> None:
    sys.stdout.reconfigure(errors="replace")  # cp1252 consoles
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dataset", type=Path, default=DEFAULT_DATASET)
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    parser.add_argument("--study", type=int, help="rang de l'etude dans le dataset trie")
    parser.add_argument("--seeds", help="x1,y1,x2,y2 pour amorcer sans cliquer")
    parser.add_argument("--seed-slice", type=int, help="coupe d'amorce (defaut : tiers inferieur cervical)")
    parser.add_argument("--lumen-hu", default=",".join(str(v) for v in LUMEN_HU))
    parser.add_argument("--candidates", action="store_true", help="numeroter les lumieres et sortir")
    parser.add_argument("--pick", help="i,j : deux candidats numerotes par --candidates")
    parser.add_argument("--self-check", action="store_true")
    args = parser.parse_args()

    if args.self_check:
        self_check()
        return
    if args.study is None:
        parser.error("--study est requis (ou --self-check)")

    low, high = (float(v) for v in args.lumen_hu.split(","))
    studies = sorted(p for p in args.dataset.iterdir() if p.is_dir())
    output = args.output / f"study{args.study:03d}"

    if args.candidates or args.pick:
        found = show_candidates(studies[args.study], output, (low, high), args.seed_slice)
        if args.candidates:
            return
        first, second = (int(v) for v in args.pick.split(","))
        picked = sorted((found[first - 1], found[second - 1]), key=lambda c: c[0])
        args.seeds = ",".join(f"{c[0]:.0f},{c[1]:.0f}" for c in picked)

    seeds = None
    if args.seeds:
        values = [float(v) for v in args.seeds.split(",")]
        seeds = [(values[0], values[1]), (values[2], values[3])]

    manifest = annotate_study(studies[args.study], output, (low, high), seeds, args.seed_slice)

    print(f"coupes etiquetees : {manifest['labelled_slices']} (amorce sur {manifest['seed_slice']})")
    for stop in manifest["stops"]:
        where = f"coupe {stop['slice_index']}"
        print(f"  {stop['side']:5} {stop['direction']:12} arret {where:12} : {stop['reason']}")
    print(f"masques : {output / 'masks'}")
    print("a relire avant tout entrainement : aucun masque non relu ne doit servir")


if __name__ == "__main__":
    main()
