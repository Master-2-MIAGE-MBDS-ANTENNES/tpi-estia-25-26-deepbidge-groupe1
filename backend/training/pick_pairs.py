"""Throwaway: propose the carotid pair from the candidate tables, and flag what to eyeball.

The rule is the one the plates showed: on an arterial-phase acquisition the common carotids
are the two large, dense lumens, one on each side of the midline, at nearly the same height.
Jugulars sit near 170-190 HU, vertebrals are far smaller, calcium is above 450 HU.
"""

import math
import re
import sys
from pathlib import Path

ARTERIAL_HU = (200.0, 460.0)
"""Above the jugular of an arterial phase, below bone and calcified plaque."""

CAROTID_AREA_MM2 = (8.0, 110.0)
MAX_HEIGHT_GAP_PX = 60
"""Both carotids sit at nearly the same height on an axial slice."""

ROW = re.compile(
    r"\s*(\d+): x=\s*(\d+) y=\s*(\d+)\s+aire=\s*([\d.]+) mm2\s+densite=\s*([\d.]+) HU"
)


def parse(text: str) -> dict[str, list[tuple[int, int, int, float, float]]]:
    studies: dict[str, list[tuple[int, int, int, float, float]]] = {}
    current = None
    for line in text.splitlines():
        if line.startswith("===== "):
            current = line.split()[1]
            studies[current] = []
        elif (match := ROW.match(line)) and current:
            number, x, y, area, hu = match.groups()
            studies[current].append((int(number), int(x), int(y), float(area), float(hu)))
    return studies


def propose(rows: list[tuple[int, int, int, float, float]]) -> tuple[list[int], str]:
    """The best mirrored pair, not the biggest lumen of each side.

    Taking the largest on each side picks a midline calcification or a jugular as readily
    as a carotid. What no other structure of the neck imitates is the *pair*: two lumens of
    the same calibre, the same density and the same height, mirrored about the midline.
    """
    plausible = [
        r
        for r in rows
        if ARTERIAL_HU[0] <= r[4] <= ARTERIAL_HU[1] and CAROTID_AREA_MM2[0] <= r[3] <= CAROTID_AREA_MM2[1]
    ]
    if not plausible:
        return [], "aucun candidat arteriel plausible"

    midline = sum(r[1] for r in rows) / len(rows)
    left = [r for r in plausible if r[1] >= midline]  # patient's left: high column index
    right = [r for r in plausible if r[1] < midline]
    if not left or not right:
        return [], "un seul cote plausible"

    def cost(pair: tuple[tuple[int, int, int, float, float], ...]) -> float:
        a, b = pair
        height = abs(a[2] - b[2]) / 20.0
        calibre = abs(math.log(a[3] / b[3])) * 3.0
        density = abs(a[4] - b[4]) / 40.0
        lateral = abs(abs(a[1] - midline) - abs(b[1] - midline)) / 25.0
        # Between two equally symmetric pairs, the carotids are the larger ones.
        size = -math.log(min(a[3], b[3])) * 0.8
        return height + calibre + density + lateral + size

    ranked = sorted(((cost((a, b)), a, b) for a in left for b in right), key=lambda t: t[0])
    score, best_left, best_right = ranked[0]

    notes = []
    if abs(best_left[2] - best_right[2]) > MAX_HEIGHT_GAP_PX:
        notes.append(f"hauteurs ecartees de {abs(best_left[2] - best_right[2])}px")
    ratio = max(best_left[3], best_right[3]) / min(best_left[3], best_right[3])
    if ratio > 2.0:
        notes.append(f"aires x{ratio:.1f}")
    if len(ranked) > 1 and ranked[1][0] - score < 0.6:
        notes.append("2e paire aussi credible")

    return [best_left[0], best_right[0]], "; ".join(notes)


text = "\n".join(Path(p).read_text(encoding="utf-8", errors="replace") for p in sys.argv[1:])
clean = certain = 0
for study, rows in sorted(parse(text).items()):
    if not rows:
        continue
    pair, notes = propose(rows)
    if not pair:
        print(f"{study}  ECARTEE   {notes}")
        continue
    certain += 1
    if not notes:
        clean += 1
    print(f"{study}  --pick {pair[0]},{pair[1]:<3} {'OK' if not notes else 'A VOIR : ' + notes}")

print(f"\n{certain} etudes amorcables, dont {clean} sans reserve")
