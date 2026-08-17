"""Screens propagated annotations on five measurable properties, before any human review.

review.py asks a human to look at every mask. That does not scale past a handful of studies,
and the eye is unreliable at contact-sheet resolution: two studies were judged unusable on a
sheet and cleared by measurement. This tool inverts the order -- measure first, then look at
what the measurements cannot settle.

Each criterion was added because a concrete study slipped past the previous ones:

  calibre     a lumen far too small to be a carotid
  symmetry    one side on the carotid, the other on a neighbouring structure
  laterality  a propagation that slid onto a vertebral artery, hard against the spine
  density     a non-opacified structure beside the vessel. The arterial phase is what
              separates artery from vein, so this is the criterion the labelling rests on
  neighbour   a jugular vein opacified just enough to pass density on its own. What it
              cannot pass is the comparison with the denser artery sitting next to it

It decides nothing on its own: it prints what to approve and what to drop, with the number
that decided. review.py --approve remains the only thing that opens the gate.

    backend/.venv/Scripts/python backend/training/screen_annotations.py
    backend/.venv/Scripts/python backend/training/screen_annotations.py --self-check

Reads data/annotations/ and the patient pixels behind it: prints aggregates only.
"""

import argparse
import json
import statistics
import sys
from dataclasses import dataclass
from pathlib import Path
from typing import Any

import cv2
import numpy as np
import pydicom
from dicom_series import find_tsa_series, hounsfield, sorted_slices
from numpy.typing import NDArray

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_DATASET = ROOT / "data" / "dataset_chu_nice_2020_2021" / "scan"
DEFAULT_ANNOTATIONS = ROOT / "data" / "annotations"

MIN_AREA_MM2 = 10.0
"""An internal carotid lumen is 4-7 mm across; below this the propagation is elsewhere."""

MAX_SIDE_RATIO = 2.5
"""Two carotids of one patient are of comparable calibre."""

MIN_LATERAL_PX = 35.0
"""Half the gap between the two masks. The vertebral arteries run in the transverse
foramina, against the vertebral body; the carotids are far more lateral."""

MIN_MEDIAN_HU = 230.0
MIN_P25_HU = 220.0
"""An opacified carotid sits near 250-350 HU. The quartile catches a study whose masks are
on the vessel for half its slices and beside it for the other half."""

MIN_BILATERAL_SLICES = 30
"""Only slices labelled on both sides train, so fewer than this is not worth its risk."""

MAX_NEIGHBOUR_GAIN_HU = 80.0
"""How much denser a vessel may be than the mask beside it. Past this the mask is on the
jugular and the carotid is the blob next door."""

NEIGHBOUR_SEARCH_MM = 20.0
"""The carotid and its jugular are adjacent; anything further is a different vessel."""

ARTERIAL_HU = (200.0, 460.0)
"""Range a neighbour must read to count as a candidate artery. The upper bound matters:
calcified plaque runs past 500 HU and would flag every mask sitting next to a plaque."""

CAROTID_AREA_MM2 = (8.0, 110.0)
"""Calibre a neighbour must have to be a plausible carotid rather than a speck of bone."""

DENSITY_SAMPLE = 12
"""Slices read per study for the density measurement. Reading them all buys nothing."""


@dataclass(frozen=True)
class Screen:
    """What one study measures, and why it was dropped if it was."""

    name: str
    bilateral: int
    area_left: float
    area_right: float
    ratio: float
    lateral_px: float
    median_hu: float
    p25_hu: float
    neighbour_gain: float
    reasons: list[str]

    @property
    def kept(self) -> bool:
        return not self.reasons


def usable_slices(manifest: dict) -> list[int]:
    """Slices carrying both sides and not rejected -- the ones dataset.py would train on."""
    sides: dict[int, set[str]] = {}
    for entry in manifest.get("masks", []):
        sides.setdefault(int(entry["slice_index"]), set()).add(str(entry["side"]))
    rejected = set(manifest.get("rejected", []))
    return sorted(i for i, seen in sides.items() if seen == {"left", "right"} and i not in rejected)


def judge(
    name: str,
    bilateral: int,
    areas: dict[str, list[float]],
    lateral_px: float,
    densities: list[float],
    neighbour_gain: float = 0.0,
) -> Screen:
    """The five criteria, applied to already measured quantities."""
    left = statistics.median(areas["left"]) if areas["left"] else 0.0
    right = statistics.median(areas["right"]) if areas["right"] else 0.0
    ratio = max(left, right) / min(left, right) if min(left, right) > 0 else float("inf")
    median_hu = statistics.median(densities) if densities else 0.0
    p25_hu = sorted(densities)[len(densities) // 4] if densities else 0.0

    reasons = []
    if min(left, right) < MIN_AREA_MM2:
        reasons.append(f"calibre {min(left, right):.0f} mm2")
    if ratio > MAX_SIDE_RATIO:
        reasons.append(f"cotes x{ratio:.1f}")
    if lateral_px < MIN_LATERAL_PX:
        reasons.append(f"{lateral_px:.0f}px de la mediane")
    if median_hu < MIN_MEDIAN_HU or p25_hu < MIN_P25_HU:
        reasons.append(f"{median_hu:.0f}/{p25_hu:.0f} HU")
    if bilateral < MIN_BILATERAL_SLICES:
        reasons.append(f"{bilateral} coupes")
    if neighbour_gain > MAX_NEIGHBOUR_GAIN_HU:
        reasons.append(f"voisin +{neighbour_gain:.0f} HU")

    return Screen(name, bilateral, left, right, ratio, lateral_px, median_hu, p25_hu, neighbour_gain, reasons)


def screen_study(study: Path, annotation_dir: Path) -> Screen | None:
    """Measure one annotated study. None when it carries no bilateral slice at all."""
    manifest = json.loads((annotation_dir / "manifest.json").read_text(encoding="utf-8"))
    usable = usable_slices(manifest)
    if not usable:
        empty = ["aucune coupe bilaterale"]
        return Screen(annotation_dir.name, 0, 0.0, 0.0, float("inf"), 0.0, 0.0, 0.0, 0.0, empty)

    areas: dict[str, list[float]] = {"left": [], "right": []}
    centres: dict[int, dict[str, float]] = {}
    for entry in manifest.get("masks", []):
        index = int(entry["slice_index"])
        if index in usable:
            areas[str(entry["side"])].append(float(entry["area_mm2"]))
            centres.setdefault(index, {})[str(entry["side"])] = float(entry["centre_x"])

    # Distance to the patient's own midline, taken as the midpoint of the two masks, so an
    # off-centre patient is not penalised for it.
    gaps = [abs(c["left"] - c["right"]) / 2 for c in centres.values() if len(c) == 2]
    lateral_px = statistics.median(gaps) if gaps else 0.0

    slices = sorted_slices(find_tsa_series(study))
    step = max(1, len(usable) // DENSITY_SAMPLE)
    densities, gains = [], []
    for slice_index in usable[::step][:DENSITY_SAMPLE]:
        mask = cv2.imread(str(annotation_dir / "masks" / f"{slice_index:04d}.png"), cv2.IMREAD_GRAYSCALE)
        ds = pydicom.dcmread(slices[slice_index], force=True)
        hu = hounsfield(ds)
        inside = hu[mask > 127]
        if inside.size:
            densities.append(float(np.median(inside)))
        gains.extend(neighbour_gains(hu, mask > 127, float(ds.PixelSpacing[0])))

    gain = statistics.median(gains) if gains else 0.0
    return judge(annotation_dir.name, len(usable), areas, lateral_px, densities, gain)


def neighbour_gains(hu: NDArray[Any], mask: NDArray[Any], spacing: float) -> list[float]:
    """How much denser than each mask the best nearby candidate artery reads, in HU.

    Negative or near zero when the mask holds the densest vessel around, which is what a
    carotid does. Strongly positive when the artery is beside the mask rather than in it.
    """
    binary = mask.astype(np.uint8)
    candidate = ((hu >= ARTERIAL_HU[0]) & (hu <= ARTERIAL_HU[1])).astype(np.uint8)
    candidate[binary > 0] = 0
    count, labels, stats, centroids = cv2.connectedComponentsWithStats(candidate, 8)
    total, mask_labels, _, mask_centroids = cv2.connectedComponentsWithStats(binary, 8)

    px_mm2 = spacing * spacing
    radius = NEIGHBOUR_SEARCH_MM / spacing
    gains = []
    for blob in range(1, total):
        inside = hu[mask_labels == blob]
        if not inside.size:
            continue
        centre_x, centre_y = mask_centroids[blob]

        best = 0.0
        for other in range(1, count):
            area = stats[other, cv2.CC_STAT_AREA] * px_mm2
            other_x, other_y = centroids[other]
            near = (other_x - centre_x) ** 2 + (other_y - centre_y) ** 2 <= radius**2
            if near and CAROTID_AREA_MM2[0] <= area <= CAROTID_AREA_MM2[1]:
                best = max(best, float(np.median(hu[labels == other])))
        if best:
            gains.append(best - float(np.median(inside)))
    return gains


def self_check() -> None:
    """Asserts each criterion rejects the case it was written for. Run with --self-check."""
    healthy = {"left": [30.0] * 40, "right": [28.0] * 40}
    assert judge("ok", 200, healthy, 55.0, [300.0] * 12).kept

    # One side on the carotid, the other on something beside it.
    lopsided = {"left": [10.0] * 40, "right": [42.0] * 40}
    assert not judge("x", 200, lopsided, 55.0, [300.0] * 12).kept

    # Both masks hugging the midline: vertebral arteries.
    assert not judge("x", 200, healthy, 12.0, [300.0] * 12).kept

    # Opacified on half the slices only -- the median passes, the quartile does not.
    half = [330.0] * 6 + [180.0] * 6
    assert not judge("x", 200, healthy, 55.0, half).kept

    # Too few slices to be worth the risk they carry.
    assert not judge("x", 12, healthy, 55.0, [300.0] * 12).kept

    # Opacified enough to pass density, but the artery is the blob next door: a jugular.
    assert not judge("x", 200, healthy, 55.0, [250.0] * 12, neighbour_gain=100.0).kept
    assert judge("x", 200, healthy, 55.0, [250.0] * 12, neighbour_gain=40.0).kept

    # A mask holding the densest vessel around: nothing beside it to prefer.
    hu = np.full((60, 60), -100.0)
    hu[20:26, 20:26] = 300.0  # the mask, opacified
    hu[20:26, 34:40] = 320.0  # a neighbour barely denser
    mask = np.zeros((60, 60), dtype=bool)
    mask[20:26, 20:26] = True
    assert neighbour_gains(hu, mask, 1.0) == [20.0]
    # Same neighbour pushed out of reach: no candidate, so nothing to compare against.
    assert neighbour_gains(hu[:, :30], mask[:, :30], 1.0) == []

    manifest = {
        "masks": [
            {"slice_index": 10, "side": "left"},
            {"slice_index": 10, "side": "right"},
            {"slice_index": 11, "side": "left"},
            {"slice_index": 12, "side": "left"},
            {"slice_index": 12, "side": "right"},
        ],
        "rejected": [12],
    }
    assert usable_slices(manifest) == [10]
    print("self-check ok")


def main() -> None:
    sys.stdout.reconfigure(errors="replace")  # cp1252 consoles
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dataset", type=Path, default=DEFAULT_DATASET)
    parser.add_argument("--annotations", type=Path, default=DEFAULT_ANNOTATIONS)
    parser.add_argument("--self-check", action="store_true")
    args = parser.parse_args()

    if args.self_check:
        self_check()
        return

    studies = sorted(p for p in args.dataset.iterdir() if p.is_dir())
    print(
        f"{'etude':10} {'bilat':>6} {'gauche':>7} {'droite':>7} "
        f"{'ratio':>6} {'ecart':>6} {'HU':>5} {'p25':>5} {'voisin':>7}  verdict"
    )

    kept, dropped = [], []
    for annotation_dir in sorted(args.annotations.glob("study*")):
        if not (annotation_dir / "manifest.json").exists():
            continue
        index = int(annotation_dir.name.removeprefix("study"))
        result = screen_study(studies[index], annotation_dir)
        if result is None:
            continue
        (kept if result.kept else dropped).append(result)
        verdict = "retenue" if result.kept else "ECARTEE " + " ; ".join(result.reasons)
        print(
            f"{result.name:10} {result.bilateral:6d} {result.area_left:7.1f} {result.area_right:7.1f} "
            f"{result.ratio:6.1f} {result.lateral_px:6.0f} {result.median_hu:5.0f} "
            f"{result.p25_hu:5.0f} {result.neighbour_gain:+7.0f}  {verdict}",
            flush=True,
        )

    print(f"\nretenues : {len(kept)} ({sum(r.bilateral for r in kept)} coupes bilaterales)")
    print(" ".join(r.name.removeprefix("study").lstrip("0") or "0" for r in kept))
    print(f"\necartees : {len(dropped)}")


if __name__ == "__main__":
    main()
