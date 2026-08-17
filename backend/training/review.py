"""Contact sheets for reviewing propagated masks, and the gate that records the review.

No mask reaches training unannounced: annotate.py sets `reviewed: false` in the
manifest, dataset building refuses anything else, and only this tool flips it. That
gate is the whole difference between this labelling and the one that produced the
model being replaced -- propagation is a machine guess until a human has looked at it.

    backend/.venv/Scripts/python backend/training/review.py --study 0
    backend/.venv/Scripts/python backend/training/review.py --study 0 --reject 233,234,240
    backend/.venv/Scripts/python backend/training/review.py --study 0 --approve

Sheets are written next to the masks, under data/: they carry patient images.
"""

import argparse
import json
import sys
from pathlib import Path

import cv2
import numpy as np
import pydicom
from dicom_series import find_tsa_series, sorted_slices, window_to_uint8

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_DATASET = ROOT / "data" / "dataset_chu_nice_2020_2021" / "scan"
DEFAULT_OUTPUT = ROOT / "data" / "annotations"

DISPLAY_PRESET = (300, 120)
TILE_PX = 192
"""Tile size on the sheet. Small enough for 20 per sheet, large enough to judge a lumen."""

CROP_MM = 90.0
"""Field kept around the neck centre: full slices waste the sheet on shoulders and air."""


def tile(ds: pydicom.Dataset, mask: np.ndarray, index: int) -> np.ndarray:
    """One reviewable tile: the slice, its mask outlined, and the slice number."""
    image = window_to_uint8(ds, *DISPLAY_PRESET)
    spacing = float(ds.PixelSpacing[0])
    half = int(CROP_MM / spacing / 2)
    # Centred on the masks, not on the image: an off-centre patient had its carotids cut
    # off at the edge of the crop, which is exactly what the reviewer needs to see.
    points = np.argwhere(mask)
    cy, cx = points.mean(axis=0).astype(int) if points.size else np.array(image.shape[:2]) // 2
    y0, y1 = max(0, cy - half), min(image.shape[0], cy + half)
    x0, x1 = max(0, cx - half), min(image.shape[1], cx + half)

    view = cv2.cvtColor(image[y0:y1, x0:x1], cv2.COLOR_GRAY2BGR)
    contours, _ = cv2.findContours(mask[y0:y1, x0:x1], cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)
    cv2.drawContours(view, contours, -1, (0, 0, 255), 1)

    view = cv2.resize(view, (TILE_PX, TILE_PX), interpolation=cv2.INTER_AREA)
    cv2.putText(view, str(index), (4, 14), cv2.FONT_HERSHEY_SIMPLEX, 0.4, (0, 255, 255), 1)
    return view


def contact_sheet(tiles: list[np.ndarray], columns: int = 5) -> np.ndarray:
    """Tiles laid out in a grid, padded to a full last row."""
    rows = [tiles[i : i + columns] for i in range(0, len(tiles), columns)]
    blank = np.zeros((TILE_PX, TILE_PX, 3), dtype=np.uint8)
    return np.vstack([np.hstack(row + [blank] * (columns - len(row))) for row in rows])


def load_manifest(output: Path) -> dict:
    path = output / "manifest.json"
    if not path.exists():
        raise SystemExit(f"aucune annotation ici : {path}")
    return json.loads(path.read_text(encoding="utf-8"))


def save_manifest(output: Path, manifest: dict) -> None:
    (output / "manifest.json").write_text(json.dumps(manifest, indent=1), encoding="utf-8")


def build_sheets(study: Path, output: Path, manifest: dict) -> list[Path]:
    """Write one contact sheet per 20 labelled slices. Returns the sheet paths."""
    series = find_tsa_series(study)
    if series is None:
        raise SystemExit("cette etude ne porte pas de serie TSA exploitable")
    slices = sorted_slices(series)

    rejected = set(manifest.get("rejected", []))
    indices = sorted(int(p.stem) for p in (output / "masks").glob("*.png"))
    tiles = []
    for index in indices:
        if index in rejected:
            continue
        mask = cv2.imread(str(output / "masks" / f"{index:04d}.png"), cv2.IMREAD_GRAYSCALE)
        tiles.append(tile(pydicom.dcmread(slices[index], force=True), (mask > 127).astype(np.uint8), index))

    written = []
    for number, start in enumerate(range(0, len(tiles), 20)):
        path = output / f"review{number:02d}.png"
        cv2.imwrite(str(path), contact_sheet(tiles[start : start + 20]))
        written.append(path)
    return written


def self_check() -> None:
    """Asserts the sheet geometry. Run with --self-check."""
    tiles = [np.zeros((TILE_PX, TILE_PX, 3), dtype=np.uint8) for _ in range(7)]
    sheet = contact_sheet(tiles, columns=5)
    # 7 tiles over 5 columns is 2 rows, the second one padded rather than ragged.
    assert sheet.shape == (2 * TILE_PX, 5 * TILE_PX, 3), sheet.shape
    assert contact_sheet(tiles[:5], columns=5).shape == (TILE_PX, 5 * TILE_PX, 3)
    print("self-check ok")


def main() -> None:
    sys.stdout.reconfigure(errors="replace")  # cp1252 consoles
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dataset", type=Path, default=DEFAULT_DATASET)
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    parser.add_argument("--study", type=int)
    parser.add_argument("--reject", help="coupes a ecarter, separees par des virgules")
    parser.add_argument("--approve", action="store_true", help="marque l'etude relue")
    parser.add_argument("--self-check", action="store_true")
    args = parser.parse_args()

    if args.self_check:
        self_check()
        return
    if args.study is None:
        parser.error("--study est requis (ou --self-check)")

    output = args.output / f"study{args.study:03d}"
    manifest = load_manifest(output)

    if args.reject:
        rejected = sorted(set(manifest.get("rejected", [])) | {int(v) for v in args.reject.split(",")})
        manifest["rejected"] = rejected
        # Rejecting invalidates an earlier approval: the set under review changed.
        manifest["reviewed"] = False
        save_manifest(output, manifest)
        print(f"coupes ecartees : {len(rejected)}")

    if args.approve:
        manifest["reviewed"] = True
        save_manifest(output, manifest)
        kept = manifest["labelled_slices"] - len(manifest.get("rejected", []))
        print(f"etude relue et approuvee : {kept} coupes retenues")
        return

    studies = sorted(p for p in args.dataset.iterdir() if p.is_dir())
    sheets = build_sheets(studies[args.study], output, manifest)
    print(f"planches ecrites : {len(sheets)}")
    for path in sheets:
        print(f"  {path}")
    print("relire, puis --reject <coupes> et enfin --approve")


if __name__ == "__main__":
    main()
