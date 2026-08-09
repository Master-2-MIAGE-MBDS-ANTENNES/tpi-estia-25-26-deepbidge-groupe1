import base64

import cv2
import numpy as np
import pytest

from infrastructure.ml.postprocess import encode_mask_png_base64, extract_carotid_areas


class TestExtractCarotidAreas:
    @staticmethod
    def _mask_with_two_blobs() -> np.ndarray:
        mask = np.zeros((20, 20), dtype=np.uint8)
        mask[8:12, 2:6] = 1  # bloc de gauche
        mask[8:12, 14:18] = 1  # bloc de droite
        return mask

    def test_no_contours_returns_zero(self) -> None:
        mask = np.zeros((20, 20), dtype=np.uint8)

        assert extract_carotid_areas(mask) == (0.0, 0.0)

    def test_single_blob_returns_only_left(self) -> None:
        mask = np.zeros((20, 20), dtype=np.uint8)
        mask[8:12, 8:12] = 1

        area_left, area_right = extract_carotid_areas(mask)

        assert area_left > 0
        assert area_right == 0.0

    def test_two_blobs_sorted_left_to_right(self) -> None:
        area_left, area_right = extract_carotid_areas(self._mask_with_two_blobs())

        assert area_left > 0
        assert area_right > 0
        assert area_left == pytest.approx(area_right)


class TestEncodeMaskPngBase64:
    def test_roundtrips_through_cv2(self) -> None:
        mask = np.zeros((10, 10), dtype=np.uint8)
        mask[2:5, 2:5] = 1

        encoded = encode_mask_png_base64(mask, width=10, height=10)
        decoded_bytes = base64.b64decode(encoded)
        decoded_image = cv2.imdecode(np.frombuffer(decoded_bytes, np.uint8), cv2.IMREAD_GRAYSCALE)

        assert decoded_image.shape == (10, 10)
        assert decoded_image.max() == 255
        assert decoded_image.min() == 0
