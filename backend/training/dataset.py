"""Assembles reviewed annotations into train/validation/test arrays.

Refuses anything a human has not signed off: annotate.py writes `reviewed: false`,
review.py alone flips it, and a study still marked false never reaches training. That
gate is the reason to trust this dataset and not the one behind the legacy model.

**The split is by study, never by slice.** Two adjacent slices of one patient are nearly
the same image; spreading them across train and validation makes the model score well on
pictures it has already seen. A flattering number is worse than no number -- it is what
would let an unusable model ship.

    backend/.venv/Scripts/python backend/training/dataset.py
    backend/.venv/Scripts/python backend/training/dataset.py --self-check

Writes data/dataset.npz. Patient pixels: it stays under data/, never committed.
"""

import argparse
import json
import sys
from pathlib import Path
from typing import Any

import cv2
import numpy as np
import pydicom
from dicom_series import find_tsa_series, sorted_slices, window_to_uint8
from numpy.typing import NDArray

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "src"))

from config import load_settings  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_DATASET = ROOT / "data" / "dataset_chu_nice_2020_2021" / "scan"
DEFAULT_ANNOTATIONS = ROOT / "data" / "annotations"
DEFAULT_OUTPUT = ROOT / "data" / "dataset.npz"

SETTINGS = load_settings()
IMG_SIZE = SETTINGS.img_width

DISPLAY_PRESET = (300, 120)
"""Angiographic windowing, the same one the annotator judged the lumens under."""

SPLIT = (0.70, 0.15, 0.15)
"""Train / validation / test, applied to studies rather than slices."""


def resize_mask(mask: NDArray[Any]) -> NDArray[Any]:
    """Downsample a binary mask without losing a thin lumen to rounding."""
    small = cv2.resize(mask.astype(np.float32), (IMG_SIZE, IMG_SIZE), interpolation=cv2.INTER_AREA)
    # Area interpolation gives the covered fraction; anything half-covered stays lumen.
    return (small >= 0.5).astype(np.uint8)


def split_studies(
    names: list[str], split: tuple[float, float, float], patients: dict[str, str] | None = None
) -> dict[str, list[str]]:
    """Studies dealt into three groups, deterministically and without overlap.

    Grouped by patient when `patients` maps a study to its PatientID: two studies of the
    same patient must never straddle the split. The dataset holds 147 distinct patients for
    149 studies (docs/DATASET.md), so this is two patients -- and two patients are enough
    to flatter a Dice measured on a handful of studies.
    """
    patients = patients or {}
    ordered = sorted(names)

    # Deal patients, not studies: a patient carries all of its studies into one group.
    units: dict[str, list[str]] = {}
    for name in ordered:
        units.setdefault(patients.get(name, name), []).append(name)
    keys = sorted(units)

    total = len(keys)
    train_end = int(round(total * split[0]))
    validation_end = train_end + int(round(total * split[1]))
    # With few patients the tail groups would round to empty; borrow from train instead.
    if total >= 3:
        train_end = min(train_end, total - 2)
        validation_end = min(max(validation_end, train_end + 1), total - 1)

    def studies_of(selected: list[str]) -> list[str]:
        return sorted(name for key in selected for name in units[key])

    return {
        "train": studies_of(keys[:train_end]),
        "validation": studies_of(keys[train_end:validation_end]),
        "test": studies_of(keys[validation_end:]),
    }


def both_sides_labelled(manifest: dict[str, Any]) -> set[int]:
    """Slices carrying a mask for both carotids.

    One side alone is not a usable label, it is a wrong one: the unmasked carotid
    becomes background, and the model is taught to miss exactly what it must find.
    Propagation routinely stops on one side before the other, so this is the common
    case, not an edge case.
    """
    sides: dict[int, set[str]] = {}
    for entry in manifest.get("masks", []):
        sides.setdefault(int(entry["slice_index"]), set()).add(str(entry["side"]))
    return {index for index, seen in sides.items() if seen == {"left", "right"}}


def load_study(study_dir: Path, annotation_dir: Path) -> tuple[list[NDArray[Any]], list[NDArray[Any]]]:
    """Reviewed slices of one study as (image, mask) pairs on the model's grid."""
    manifest = json.loads((annotation_dir / "manifest.json").read_text(encoding="utf-8"))
    if not manifest.get("reviewed"):
        raise ValueError(f"{annotation_dir.name} n'est pas relue")

    series = find_tsa_series(study_dir)
    if series is None:
        raise ValueError(f"{annotation_dir.name} n'a plus de serie TSA")
    slices = sorted_slices(series)
    rejected = set(manifest.get("rejected", []))
    complete = both_sides_labelled(manifest)

    images, masks = [], []
    for path in sorted((annotation_dir / "masks").glob("*.png")):
        index = int(path.stem)
        if index in rejected or index not in complete:
            continue
        ds = pydicom.dcmread(slices[index], force=True)
        image = window_to_uint8(ds, *DISPLAY_PRESET)
        images.append(cv2.resize(image, (IMG_SIZE, IMG_SIZE), interpolation=cv2.INTER_AREA))
        masks.append(resize_mask(cv2.imread(str(path), cv2.IMREAD_GRAYSCALE) > 127))
    return images, masks


def patients_of(studies: list[Path], names: list[str]) -> dict[str, str]:
    """PatientID of each study, read from its first slice. Falls back to the study name so
    an unreadable header isolates that study rather than merging it with another."""
    mapping = {}
    for name in names:
        series = find_tsa_series(studies[int(name.removeprefix("study"))])
        patient = None
        if series is not None:
            first = sorted_slices(series)[0]
            patient = str(getattr(pydicom.dcmread(first, force=True), "PatientID", "") or "")
        mapping[name] = patient or name
    return mapping


def build(dataset: Path, annotations: Path, output: Path) -> dict[str, Any]:
    """Assemble every reviewed study into one npz, split by study."""
    reviewed = []
    skipped = []
    for annotation_dir in sorted(annotations.glob("study*")):
        manifest_path = annotation_dir / "manifest.json"
        if not manifest_path.exists():
            continue
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        (reviewed if manifest.get("reviewed") else skipped).append(annotation_dir.name)

    if not reviewed:
        raise SystemExit("aucune etude relue : passer review.py --approve avant d'assembler")

    studies = sorted(p for p in dataset.iterdir() if p.is_dir())
    groups = split_studies(reviewed, SPLIT, patients_of(studies, reviewed))
    arrays: dict[str, NDArray[Any]] = {}
    counts = {}

    for group, names in groups.items():
        images: list[NDArray[Any]] = []
        masks: list[NDArray[Any]] = []
        for name in names:
            index = int(name.removeprefix("study"))
            study_images, study_masks = load_study(studies[index], annotations / name)
            images.extend(study_images)
            masks.extend(study_masks)
        counts[group] = {"etudes": len(names), "coupes": len(images)}
        arrays[f"{group}_x"] = (
            np.asarray(images, dtype=np.float32).reshape(-1, IMG_SIZE, IMG_SIZE, 1) / 255.0
            if images
            else np.zeros((0, IMG_SIZE, IMG_SIZE, 1), np.float32)
        )
        arrays[f"{group}_y"] = (
            np.asarray(masks, dtype=np.float32).reshape(-1, IMG_SIZE, IMG_SIZE, 1)
            if masks
            else np.zeros((0, IMG_SIZE, IMG_SIZE, 1), np.float32)
        )

    output.parent.mkdir(parents=True, exist_ok=True)
    np.savez_compressed(output, **arrays)
    return {"groupes": counts, "etudes_non_relues": skipped}


def self_check() -> None:
    """Asserts the split never leaks a study and the mask survives downsampling."""
    names = [f"study{i:03d}" for i in range(10)]
    groups = split_studies(names, SPLIT)
    assert sum(len(v) for v in groups.values()) == len(names)
    assert set(groups["train"]) | set(groups["validation"]) | set(groups["test"]) == set(names)
    # The whole point: no study appears in two groups.
    for a, b in (("train", "validation"), ("train", "test"), ("validation", "test")):
        assert not set(groups[a]) & set(groups[b]), (a, b)
    # Even three studies must leave something to validate and test on.
    tiny = split_studies(names[:3], SPLIT)
    assert all(tiny[g] for g in ("train", "validation", "test")), tiny

    # Two studies of one patient land in the same group, whatever the split would have done.
    twice = {name: ("patientA" if name in ("study000", "study009") else name) for name in names}
    grouped = split_studies(names, SPLIT, twice)
    together = [g for g, members in grouped.items() if "study000" in members]
    assert "study009" in grouped[together[0]], grouped
    assert sum(len(v) for v in grouped.values()) == len(names)

    # A 6 mm lumen at 512 must still be a lumen at 256, not rounded away.
    mask = np.zeros((512, 512), dtype=bool)
    cv2.circle(mask.view(np.uint8), (256, 256), 7, 1, -1)
    assert resize_mask(mask).sum() > 0

    # A slice labelled on one side only teaches the model to miss the other carotid.
    manifest = {
        "masks": [
            {"slice_index": 10, "side": "left"},
            {"slice_index": 10, "side": "right"},
            {"slice_index": 11, "side": "left"},
        ]
    }
    assert both_sides_labelled(manifest) == {10}
    print("self-check ok")


def main() -> None:
    sys.stdout.reconfigure(errors="replace")  # cp1252 consoles
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dataset", type=Path, default=DEFAULT_DATASET)
    parser.add_argument("--annotations", type=Path, default=DEFAULT_ANNOTATIONS)
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    parser.add_argument("--self-check", action="store_true")
    args = parser.parse_args()

    if args.self_check:
        self_check()
        return

    report = build(args.dataset, args.annotations, args.output)
    for group, counts in report["groupes"].items():
        print(f"{group:11} : {counts['etudes']:3d} etudes, {counts['coupes']:5d} coupes")
    if report["etudes_non_relues"]:
        print(f"ecartees faute de relecture : {len(report['etudes_non_relues'])}")
    print(f"ecrit : {args.output}")


if __name__ == "__main__":
    main()
