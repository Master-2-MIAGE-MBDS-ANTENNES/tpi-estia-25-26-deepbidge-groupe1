"""Measures the legacy U-Net on real studies, through the production pipeline.

Answers issue #11: every displayed figure comes from this mask, and its quality had
never been quantified. Reuses src/infrastructure/ml/ rather than reimplementing it,
so what is measured here is what the service actually runs.

No ground-truth segmentation exists for this dataset, so Dice/IoU are out of reach.
What is measured instead are structural properties a carotid mask must hold, and
which break the downstream NASCET when they fail:

  - bilaterality: the two retained contours straddle the midline (left vs right).
    contour_areas() names them "left" and "right"; if both sit on the same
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

from dicom_series import (  # noqa: E402
    MARGIN_SLICES,
    detect_neck_range,
    find_tsa_series,
    select_neck_range,
    sorted_slices,
    window_to_uint8,
)

from config import load_settings  # noqa: E402
from domain.stenosis import StenosisMeasurementError, measure_stenosis  # noqa: E402
from infrastructure.ml.model import StenosisModel  # noqa: E402
from infrastructure.ml.postprocess import contour_areas, select_carotid_contours  # noqa: E402
from infrastructure.ml.preprocess import preprocess_image  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_DATASET = ROOT / "data" / "dataset_chu_nice_2020_2021" / "scan"
DEFAULT_MODEL = ROOT / "backend" / "models" / "carotide_detector_v2.h5"

# Read from the service settings rather than copied: a tool measuring the model with
# a threshold the service does not use would measure a different model.
SETTINGS = load_settings()
IMG_SIZE = SETTINGS.img_width  # the model's input grid, square, and what the client encodes
THRESHOLD = SETTINGS.threshold

# WindowingPresetService.Presets, the three a reader would try on a neck angio-CT.
PRESETS = {"angio-carotides": (300, 120), "tissus-mous-cou": (350, 70), "contraste-standard": (400, 50)}

CAROTID_DIAMETER_MM = (3.0, 9.0)
"""Plausible lumen calibre. An internal carotid is 4-7 mm; this is deliberately wider."""

MIDLINE_MARGIN_PX = 10
"""A carotid never sits on the midline. Without this, a contour on the spine counts as a side."""


@dataclass
class SliceResult:
    """What one slice yielded, for one windowing preset."""

    contours: int
    bilateral: bool
    diameters_mm: list[float]


def is_bilateral(centres: list[float]) -> bool:
    """True when two contours sit clear of the midline, one on each side.

    This is the split contour_areas() assumes when it labels them left and right; a carotid
    is never median, so a contour on the spine does not count. Order-independent on purpose:
    select_carotid_contours returns patient order, not ascending abscissa.
    """
    midline = IMG_SIZE / 2
    return len(centres) == 2 and (
        min(centres) < midline - MIDLINE_MARGIN_PX and max(centres) > midline + MIDLINE_MARGIN_PX
    )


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
    assert is_bilateral([mid + 40, mid - 40])  # same pair, the order production now returns
    assert not is_bilateral([mid - 40, mid - 20])  # both on the same side of the patient
    assert not is_bilateral([mid - 40, mid + 1])  # the spine is not a side
    assert not is_bilateral([mid - 40])  # a single contour is not a pair
    print("self-check ok")


def evaluate_slice(model: StenosisModel, ds: pydicom.Dataset, width: int, center: int) -> SliceResult:
    """Run the production pipeline on one slice and describe the mask it produced."""
    image = window_to_uint8(ds, width, center)
    resized = cv2.resize(image, (IMG_SIZE, IMG_SIZE), interpolation=cv2.INTER_AREA)
    mask = model.predict_masks([preprocess_image(resized, IMG_SIZE, IMG_SIZE)], IMG_SIZE, IMG_SIZE)[0]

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


SURGICAL_THRESHOLD_PERCENT = 70.0
"""NASCET degree above which the rule table stops recommending medical treatment alone."""


def study_nascet(
    model: StenosisModel, band: list[Path], width: int, center: int
) -> tuple[float | None, float | None]:
    """The NASCET degree of each carotid of one study, through the production pipeline.

    Returns None for a side the domain refuses to measure, which is the same answer the
    service would give.
    """
    areas_left: list[float] = []
    areas_right: list[float] = []
    spacing_mm: tuple[float, float] | None = None

    for path in band:
        ds = pydicom.dcmread(path, force=True)
        pixel_spacing = getattr(ds, "PixelSpacing", None)
        if pixel_spacing is None:
            continue

        image = window_to_uint8(ds, width, center)
        resized = cv2.resize(image, (IMG_SIZE, IMG_SIZE), interpolation=cv2.INTER_AREA)
        mask = model.predict_masks([preprocess_image(resized, IMG_SIZE, IMG_SIZE)], IMG_SIZE, IMG_SIZE)[0]

        left, right = contour_areas(select_carotid_contours(mask), IMG_SIZE)
        areas_left.append(left)
        areas_right.append(right)
        # Areas are counted on the model's grid, so the spacing has to follow it.
        spacing_mm = (
            float(pixel_spacing[0]) * ds.Rows / IMG_SIZE,
            float(pixel_spacing[1]) * ds.Columns / IMG_SIZE,
        )

    if spacing_mm is None:
        return None, None

    def degree(areas: list[float]) -> float | None:
        try:
            return measure_stenosis(areas, spacing_mm).nascet_percent
        except StenosisMeasurementError:
            return None

    return degree(areas_left), degree(areas_right)


def report_nascet(degrees: list[tuple[float | None, float | None]]) -> None:
    """Every patient of this dataset underwent an endarterectomy, so at least one carotid
    was severely stenotic. That is a ground truth the registry gives for free, and it needs
    no radiologist: a pipeline that finds no severe stenosis on either side is wrong."""
    studies = len(degrees)
    if studies == 0:
        print("aucune etude mesuree")
        return

    measurable = [d for d in degrees if d[0] is not None or d[1] is not None]
    worst = [max(d for d in pair if d is not None) for pair in measurable]
    reaching = [w for w in worst if w >= SURGICAL_THRESHOLD_PERCENT]
    both_sides = [d for d in degrees if d[0] is not None and d[1] is not None]

    print(f"\n== NASCET contre le registre operatoire ({studies} etudes) ==")
    print("   Tous ces patients ont ete operes : au moins une carotide etait serree.")
    print(f"  au moins un cote mesurable  : {len(measurable):3d} ({len(measurable) / studies:6.1%})")
    print(f"  les deux cotes mesurables   : {len(both_sides):3d} ({len(both_sides) / studies:6.1%})")
    if worst:
        print(f"  NASCET max median           : {statistics.median(worst):5.1f} %")
        print(
            f"  atteignant {SURGICAL_THRESHOLD_PERCENT:.0f} %            : "
            f"{len(reaching):3d} / {len(worst)} ({len(reaching) / len(worst):6.1%})"
        )


def dump_overlay(path: Path, image: np.ndarray, model: StenosisModel) -> None:
    """Write one slice with its retained contours drawn, for visual review."""
    resized = cv2.resize(image, (IMG_SIZE, IMG_SIZE), interpolation=cv2.INTER_AREA)
    mask = model.predict_masks([preprocess_image(resized, IMG_SIZE, IMG_SIZE)], IMG_SIZE, IMG_SIZE)[0]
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
    parser.add_argument(
        "--nascet",
        action="store_true",
        help="confronte le NASCET produit au registre operatoire (tous ces patients ont ete operes)",
    )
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
    degrees: list[tuple[float | None, float | None]] = []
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

        if args.nascet:
            degrees.append(study_nascet(model, chosen, w, c))
            continue

        for index, path in enumerate(chosen):
            ds = pydicom.dcmread(path, force=True)
            for name, (width, center) in PRESETS.items():
                results[name].append(evaluate_slice(model, ds, width, center))
            if args.dump and index % 5 == 0:
                target = args.dump / f"study{evaluated:02d}_slice{index:02d}.png"
                dump_overlay(target, window_to_uint8(ds, w, c), model)

    if args.nascet:
        report_nascet(degrees)
        return

    print(f"\n== resultats ({evaluated} etudes, {skipped} ecartees faute de serie TSA) ==")
    for name in PRESETS:
        report(name, results[name], evaluated)


if __name__ == "__main__":
    main()
