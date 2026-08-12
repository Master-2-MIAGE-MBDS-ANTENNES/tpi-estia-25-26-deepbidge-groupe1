"""Measures the legacy U-Net on real studies, through the production pipeline.

Answers issue #11: every displayed figure comes from this mask, and its quality had
never been quantified. Reuses src/infrastructure/ml/ rather than reimplementing it,
so what is measured here is what the service actually runs.

No ground-truth segmentation exists for this dataset, so Dice/IoU are out of reach.
What is measured instead are structural properties a carotid mask must hold, and
which break the downstream NASCET when they fail:

  - bilaterality: the two retained contours straddle the midline (left vs right).
    extract_carotid_areas() names them "left" and "right"; if both sit on the same
    side, NASCET is computed on the wrong vessel and nothing signals it.
  - calibre plausibility: an internal carotid lumen is 4-7 mm across.
  - detection rate: how many slices yield two contours, one, or none.

Only aggregates are printed: no patient identifier, no image, ever. Overlays written
by --dump land in data/, which is git-ignored.

    backend/.venv/Scripts/pip install pydicom
    backend/.venv/Scripts/python backend/tools/model-eval.py [--studies N] [--slices N] [--dump DIR]

ponytail: pydicom stays out of pyproject (the service receives PNGs, never DICOM) but
installs into the service venv, which already carries the TensorFlow this tool needs.
"""

import argparse
import statistics
import sys
from dataclasses import dataclass
from pathlib import Path

import cv2
import numpy as np
import pydicom

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "src"))

from config import load_settings  # noqa: E402
from infrastructure.ml.model import StenosisModel  # noqa: E402
from infrastructure.ml.postprocess import select_carotid_contours  # noqa: E402
from infrastructure.ml.preprocess import preprocess_image  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_DATASET = ROOT / "data" / "dataset_chu_nice_2020_2021" / "scan"
DEFAULT_MODEL = ROOT / "backend" / "models" / "carotide_detector_v2.h5"

# Read from the service settings rather than copied: a tool measuring the model with
# a threshold the service does not use would measure a different model.
SETTINGS = load_settings()
IMG_SIZE = SETTINGS.img_width  # the model's input grid, square, and what the client encodes
THRESHOLD = SETTINGS.threshold
MIN_SLICES = 40  # same TSA-series threshold as tools/dataset-linkage.py

# WindowingPresetService.Presets, the three a reader would try on a neck angio-CT.
PRESETS = {"angio-carotides": (300, 120), "tissus-mous-cou": (350, 70), "contraste-standard": (400, 50)}

CAROTID_DIAMETER_MM = (3.0, 9.0)
"""Plausible lumen calibre. An internal carotid is 4-7 mm; this is deliberately wider."""

MIDLINE_MARGIN_PX = 10
"""A carotid never sits on the midline. Without this, a contour on the spine counts as a side."""

# NeckDetectionSettings.Default, calibrated on this dataset (HISTORY.md 2026-08-07, O1).
# Measuring the model outside the range the product analyses would measure nothing useful.
SEARCH_RANGE_FRACTION = 0.25
BOUNDARY_RATIO_OF_PEAK = 0.90
AIR_INTENSITY_THRESHOLD = 40
MARGIN_SLICES = 60


@dataclass
class SliceResult:
    """What one slice yielded, for one windowing preset."""

    contours: int
    bilateral: bool
    diameters_mm: list[float]


def window_to_uint8(ds: pydicom.Dataset, width: int, center: int) -> np.ndarray:
    """DICOM pixels to 8-bit grayscale, mirroring desktop DicomWindowRenderer."""
    hu = ds.pixel_array.astype(np.float32)
    hu = float(getattr(ds, "RescaleSlope", 1.0)) * hu + float(getattr(ds, "RescaleIntercept", 0.0))
    scaled = ((hu - (center - 0.5)) / (width - 1) + 0.5) * 255.0
    # clip replaces the renderer's two explicit branches: same result, under one grey level apart.
    return np.clip(scaled, 0, 255).astype(np.uint8)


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


def is_bilateral(centres: list[float]) -> bool:
    """True when two contours sit clear of the midline, one on each side.

    This is the split extract_carotid_areas() assumes when it labels them left and
    right; a carotid is never median, so a contour on the spine does not count.
    """
    midline = IMG_SIZE / 2
    return len(centres) == 2 and (
        centres[0] < midline - MIDLINE_MARGIN_PX and centres[1] > midline + MIDLINE_MARGIN_PX
    )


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
        image = window_to_uint8(ds, width, center)
        ratios[index] = float((image < AIR_INTENSITY_THRESHOLD).mean())

    return select_neck_range(ratios, centre)


def self_check() -> None:
    """Asserts the ported heuristic and the bilaterality rule. Run with --self-check."""
    # A plateau of air around the neck, shoulders and skull below the boundary.
    curve = {i: (0.60 if 100 <= i <= 200 else 0.20) for i in range(0, 300)}
    top, bottom = select_neck_range(curve, fallback=150)
    assert top == 100 - MARGIN_SLICES, top
    assert bottom == 200 + MARGIN_SLICES, bottom

    # A flat curve keeps the whole searched window rather than collapsing to one slice.
    assert select_neck_range({i: 0.0 for i in range(50)}, fallback=25) == (0, 49)

    mid = IMG_SIZE / 2
    assert is_bilateral([mid - 40, mid + 40])  # one carotid each side
    assert not is_bilateral([mid - 40, mid - 20])  # both on the patient's right
    assert not is_bilateral([mid - 40, mid + 1])  # the spine is not a side
    assert not is_bilateral([mid - 40])  # a single contour is not a pair
    print("self-check ok")


def evaluate_slice(model: StenosisModel, ds: pydicom.Dataset, width: int, center: int) -> SliceResult:
    """Run the production pipeline on one slice and describe the mask it produced."""
    image = window_to_uint8(ds, width, center)
    resized = cv2.resize(image, (IMG_SIZE, IMG_SIZE), interpolation=cv2.INTER_AREA)
    mask = model.predict_mask(preprocess_image(resized, IMG_SIZE, IMG_SIZE), IMG_SIZE, IMG_SIZE)

    contours = select_carotid_contours(mask)
    spacing = getattr(ds, "PixelSpacing", None)
    # Areas come out on the 256 grid; PixelSpacing describes the native slice.
    scale = (float(spacing[0]) * ds.Rows / IMG_SIZE, float(spacing[1]) * ds.Columns / IMG_SIZE)

    diameters, centres = [], []
    for contour in contours:
        area_mm2 = cv2.contourArea(contour) * scale[0] * scale[1]
        diameters.append(2.0 * float(np.sqrt(area_mm2 / np.pi)))
        moments = cv2.moments(contour)
        centres.append(moments["m10"] / moments["m00"])

    return SliceResult(len(contours), is_bilateral(centres), diameters)


def dump_overlay(path: Path, image: np.ndarray, model: StenosisModel) -> None:
    """Write one slice with its retained contours drawn, for visual review."""
    resized = cv2.resize(image, (IMG_SIZE, IMG_SIZE), interpolation=cv2.INTER_AREA)
    mask = model.predict_mask(preprocess_image(resized, IMG_SIZE, IMG_SIZE), IMG_SIZE, IMG_SIZE)
    overlay = cv2.cvtColor(resized, cv2.COLOR_GRAY2BGR)
    cv2.drawContours(overlay, select_carotid_contours(mask), -1, (0, 0, 255), 1)
    cv2.imwrite(str(path), overlay)


def report(preset: str, results: list[SliceResult], studies: int) -> None:
    total = len(results)
    if total == 0:
        print(f"  {preset:20} aucune coupe evaluee")
        return

    two = sum(r.contours >= 2 for r in results)
    one = sum(r.contours == 1 for r in results)
    none = sum(r.contours == 0 for r in results)
    bilateral = sum(r.bilateral for r in results)
    same_side = two - bilateral

    diameters = [d for r in results for d in r.diameters_mm]
    low, high = CAROTID_DIAMETER_MM
    plausible = sum(low <= d <= high for d in diameters)

    print(f"  {preset:20} n={total} coupes sur {studies} etudes")
    print(f"    deux contours       : {two:5d} ({two / total:6.1%})")
    print(f"      dont bilateraux   : {bilateral:5d} ({bilateral / total:6.1%})")
    print(f"      dont meme cote    : {same_side:5d} ({same_side / total:6.1%})  <- NASCET fausse")
    print(f"    un seul contour     : {one:5d} ({one / total:6.1%})")
    print(f"    aucun contour       : {none:5d} ({none / total:6.1%})")
    if diameters:
        print(
            f"    diametre equivalent : median={statistics.median(diameters):5.2f} mm  "
            f"dans [{low}, {high}] mm : {plausible}/{len(diameters)} ({plausible / len(diameters):.1%})"
        )


def main() -> None:
    sys.stdout.reconfigure(errors="replace")  # cp1252 consoles
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dataset", type=Path, default=DEFAULT_DATASET)
    parser.add_argument("--model", type=Path, default=DEFAULT_MODEL)
    parser.add_argument("--studies", type=int, default=10, help="etudes echantillonnees")
    parser.add_argument("--slices", type=int, default=20, help="coupes par etude")
    parser.add_argument("--dump", type=Path, help="dossier d'overlays pour revue visuelle")
    parser.add_argument("--self-check", action="store_true", help="verifie la logique, sans dataset")
    args = parser.parse_args()

    if args.self_check:
        self_check()
        return

    model = StenosisModel(str(args.model), THRESHOLD)
    if not model.is_loaded:
        sys.exit(f"modele non charge : {args.model}")

    candidates = sorted(p for p in args.dataset.iterdir() if p.is_dir())
    # Evenly spaced rather than the first N: consecutive folders share an export batch.
    step = max(1, len(candidates) // args.studies)
    sampled = candidates[::step][: args.studies]

    if args.dump:
        args.dump.mkdir(parents=True, exist_ok=True)

    results: dict[str, list[SliceResult]] = {name: [] for name in PRESETS}
    evaluated = 0
    skipped = 0

    for study in sampled:
        series = find_tsa_series(study)
        if series is None:
            skipped += 1  # folder names are pseudonymised identifiers: count them, never print them
            continue

        slices = sorted_slices(series)
        w, c = PRESETS["angio-carotides"]
        top, bottom = detect_neck_range(slices, w, c)
        band = slices[top : bottom + 1]
        step_slice = max(1, len(band) // args.slices)
        chosen = band[::step_slice][: args.slices]

        evaluated += 1
        print(f"etude {evaluated} : {len(chosen)} coupes sur {len(band)} cervicales ({len(slices)} au total)")

        for index, path in enumerate(chosen):
            ds = pydicom.dcmread(path, force=True)
            for name, (width, center) in PRESETS.items():
                results[name].append(evaluate_slice(model, ds, width, center))
            if args.dump and index % 5 == 0:
                w, c = PRESETS["angio-carotides"]
                target = args.dump / f"study{evaluated:02d}_slice{index:02d}.png"
                dump_overlay(target, window_to_uint8(ds, w, c), model)

    print(f"\n== resultats ({evaluated} etudes, {skipped} ecartees faute de serie TSA) ==")
    for name in PRESETS:
        report(name, results[name], evaluated)


if __name__ == "__main__":
    main()
