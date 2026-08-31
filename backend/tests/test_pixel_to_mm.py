"""Pixels -> mm, from the model's mask through to `SideMeasurement` (#34).

The `stenosis.py` tests start from areas already in pixels, so they cannot see that the
mask and the received `PixelSpacing` describe different grids. This one starts at the mask.
"""

import base64
import math
from typing import Any

import cv2
import numpy as np
import pytest
from fastapi.testclient import TestClient
from numpy.typing import NDArray

from infrastructure.ml.model import StenosisModel

MASK_SIZE = 256
"""The model's working resolution (`AI_API_IMG_WIDTH`/`_HEIGHT`)."""

SLICE_SIZE = 512
"""Resolution of the slices sent, the one the request's `pixel_spacing_mm` describes."""

PIXEL_SPACING_MM = 0.45
# Sized so the equivalent diameters land in carotid territory: at this grid a side of 30 px
# described a 29 mm lumen, which stenosis.py now rejects as not being a vessel.
LESION_SIDE_PX = 6
REFERENCE_SIDE_PX = 13


def _slice_b64() -> str:
    _, buffer = cv2.imencode(".png", np.zeros((SLICE_SIZE, SLICE_SIZE), dtype=np.uint8))
    return base64.b64encode(buffer).decode("ascii")


def _mask(side_px: int) -> NDArray[Any]:
    """One square lumen per carotid: the contour area is then exactly (side - 1)^2 px."""
    mask = np.zeros((MASK_SIZE, MASK_SIZE), dtype=np.uint8)
    mask[100 : 100 + side_px, 60 : 60 + side_px] = 1
    mask[100 : 100 + side_px, 160 : 160 + side_px] = 1
    return mask


def test_lumen_diameter_follows_the_grid_the_areas_were_counted_on(
    client: TestClient, monkeypatch: pytest.MonkeyPatch
) -> None:
    """512 slices, 256 mask: a diameter converted at the received `pixel_spacing` is halved."""
    batch = np.stack([_mask(REFERENCE_SIDE_PX), _mask(LESION_SIDE_PX), _mask(REFERENCE_SIDE_PX)])
    monkeypatch.setattr(StenosisModel, "predict_masks", lambda self, images, width, height: batch)

    response = client.post(
        "/api/v2/detect-stenosis",
        json={
            "images": [_slice_b64()] * 3,
            "pixel_spacing_mm": [PIXEL_SPACING_MM, PIXEL_SPACING_MM],
        },
    )

    assert response.status_code == 200
    data = response.json()
    lesion_area_px2 = float((LESION_SIDE_PX - 1) ** 2)
    # Areas stay those of the mask: they are the areas of the masks returned alongside.
    assert data["areas_left_px2"][1] == lesion_area_px2

    mask_spacing_mm = PIXEL_SPACING_MM * SLICE_SIZE / MASK_SIZE
    expected_mm = 2.0 * math.sqrt(lesion_area_px2 * mask_spacing_mm**2 / math.pi)
    assert data["left"]["d_stenosis_mm"] == pytest.approx(expected_mm, abs=0.001)
    assert data["right"]["d_stenosis_mm"] == pytest.approx(expected_mm, abs=0.001)
