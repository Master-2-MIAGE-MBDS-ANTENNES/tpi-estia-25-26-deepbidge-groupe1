"""Masque de segmentation -> contours -> aires, et encodage du masque en PNG base64."""

import base64
from typing import Any

import cv2
import numpy as np
from numpy.typing import NDArray


def extract_carotid_areas(mask: NDArray[Any]) -> tuple[float, float]:
    """Extrait les aires (en pixels^2) des deux plus grands contours, tries gauche->droite."""
    _, thresh = cv2.threshold((mask * 255).astype(np.uint8), 127, 255, cv2.THRESH_BINARY)
    contours, _ = cv2.findContours(thresh, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)

    shapes = []
    for cnt in contours:
        area = cv2.contourArea(cnt)
        moments = cv2.moments(cnt)
        if moments["m00"] != 0:
            cx = int(moments["m10"] / moments["m00"])
            shapes.append({"area": area, "cx": cx})

    shapes.sort(key=lambda s: s["cx"])

    if len(shapes) >= 2:
        return shapes[0]["area"], shapes[1]["area"]
    if len(shapes) == 1:
        return shapes[0]["area"], 0.0
    return 0.0, 0.0


def encode_mask_png_base64(mask: NDArray[Any], width: int, height: int) -> str:
    mask_img = (mask.reshape(height, width) * 255).astype(np.uint8)
    _, buffer = cv2.imencode(".png", mask_img)
    return base64.b64encode(buffer).decode("utf-8")
