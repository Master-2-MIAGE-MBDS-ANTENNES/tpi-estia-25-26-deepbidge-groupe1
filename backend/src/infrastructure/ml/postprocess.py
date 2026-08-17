import base64
from collections.abc import Sequence
from typing import Any

import cv2
import numpy as np
from numpy.typing import NDArray

Contour = NDArray[Any]


def select_carotid_contours(mask: NDArray[Any]) -> list[Contour]:
    """The largest contour on each side of the midline, at most one per side.

    Sorting by area is what rejects noise: a real mask carries dozens of blobs, so taking
    the two leftmost measures two blobs on the same side of the patient, or two edge
    artefacts. But the two largest overall are not a pair either -- a carotid and the
    jugular beside it outrank the carotid opposite, and that side came out unmeasurable
    while the vessel was plainly segmented. Measured on the test studies: 17.1% of slices.

    Nothing is invented for a side that holds no contour: it stays absent, and the domain
    reports it unmeasurable. No size ratio between the two either -- a tight stenosis is
    exactly the case where one lumen is several times smaller than the other.
    """
    flat = np.squeeze(mask)
    _, thresh = cv2.threshold((flat * 255).astype(np.uint8), 127, 255, cv2.THRESH_BINARY)
    contours, _ = cv2.findContours(thresh, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)
    midline = flat.shape[1] / 2

    largest: dict[bool, tuple[float, float, Contour]] = {}
    for contour in contours:
        moments = cv2.moments(contour)
        if moments["m00"] == 0:
            continue
        centre_x = moments["m10"] / moments["m00"]
        shape = (cv2.contourArea(contour), centre_x, contour)
        side = centre_x >= midline
        if side not in largest or shape[0] > largest[side][0]:
            largest[side] = shape

    # Ascending abscissa: a deterministic order, not a side. contour_areas decides that.
    return [contour for _, _, contour in sorted(largest.values(), key=lambda shape: shape[1])]


def contour_areas(contours: Sequence[Contour], image_width: int) -> tuple[float, float]:
    """Areas (px^2) of the retained carotids, the patient's left one first.

    The side comes from the contour's position relative to the midline, never from its rank.
    In an axial acquisition the column index grows towards the patient's left, so a contour
    past the midline is on the patient's LEFT -- the blob further right in the image.

    A slice where the model finds a contour on one side only therefore leaves the other at
    zero rather than borrowing this one. That side then comes out unmeasurable with a named
    reason, which is the failure #11 measured and that nothing used to signal.

    ponytail: assumes ImageOrientationPatient = [1,0,0,0,1,0], which 39 of 40 measured
    studies carry. A series acquired otherwise would have to send its orientation.
    """
    midline = image_width / 2
    left = right = 0.0

    for contour in contours:
        moments = cv2.moments(contour)
        if moments["m00"] == 0:
            continue

        centre_x = moments["m10"] / moments["m00"]
        area = float(cv2.contourArea(contour))
        if centre_x >= midline:
            left = max(left, area)
        else:
            right = max(right, area)

    return left, right


def encode_contours_png_base64(contours: Sequence[Contour], width: int, height: int) -> str:
    """The retained contours as a filled mask: the image shows what was measured.

    Returning the raw mask showed dozens of blobs next to two numbers taken from two of
    them, without ever saying which two.
    """
    retained = np.zeros((height, width), dtype=np.uint8)
    cv2.drawContours(retained, list(contours), -1, 255, thickness=cv2.FILLED)
    _, buffer = cv2.imencode(".png", retained)
    return base64.b64encode(buffer).decode("utf-8")
