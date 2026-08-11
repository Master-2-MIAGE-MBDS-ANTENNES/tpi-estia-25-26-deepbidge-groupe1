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

    @staticmethod
    def _noisy_mask() -> np.ndarray:
        """Un masque reel : les deux vaisseaux, et du bruit plus a gauche qu'eux."""
        mask = np.zeros((40, 40), dtype=np.uint8)
        mask[3:5, 1:3] = 1  # bruit, le plus a gauche
        mask[30:32, 4:6] = 1  # bruit, deuxieme plus a gauche
        mask[18:26, 10:18] = 1  # vaisseau gauche
        mask[18:26, 26:34] = 1  # vaisseau droit
        return mask

    def test_noise_left_of_the_vessels_is_not_measured(self) -> None:
        # Le tri se faisait par abscisse : les deux taches les plus a gauche etaient
        # mesurees, c'est-a-dire le bruit, et les carotides etaient ignorees.
        area_left, area_right = extract_carotid_areas(self._noisy_mask())

        assert area_left == pytest.approx(area_right)
        assert area_left > 25  # les vaisseaux (7x7 de contour), pas le bruit (1x1)

    def test_keeps_the_two_largest_even_when_a_third_blob_is_bigger_than_noise(self) -> None:
        mask = np.zeros((40, 40), dtype=np.uint8)
        mask[2:8, 2:8] = 1  # moyenne, la plus a gauche
        mask[18:30, 12:24] = 1  # la plus grande
        mask[18:28, 28:38] = 1  # la deuxieme plus grande

        area_left, area_right = extract_carotid_areas(mask)

        assert area_left > area_right > 0  # les deux grandes, dans l'ordre anatomique
        assert area_left == pytest.approx(
            cv2.contourArea(np.array([[[12, 18]], [[23, 18]], [[23, 29]], [[12, 29]]], dtype=np.int32))
        )


class TestEncodeMaskPngBase64:
    @staticmethod
    def _decode(encoded: str) -> np.ndarray:
        raw = base64.b64decode(encoded)
        return cv2.imdecode(np.frombuffer(raw, np.uint8), cv2.IMREAD_GRAYSCALE)

    def test_roundtrips_through_cv2(self) -> None:
        mask = np.zeros((10, 10), dtype=np.uint8)
        mask[2:5, 2:5] = 1

        decoded_image = self._decode(encode_mask_png_base64(mask, width=10, height=10))

        assert decoded_image.shape == (10, 10)
        assert decoded_image.max() == 255
        assert decoded_image.min() == 0

    def test_shows_only_what_was_measured(self) -> None:
        # Le masque brut affichait des dizaines de taches a cote de deux chiffres issus
        # de deux d'entre elles : impossible de juger si les bons vaisseaux etaient vus.
        mask = np.zeros((40, 40), dtype=np.uint8)
        mask[3:5, 1:3] = 1  # bruit
        mask[18:26, 10:18] = 1  # vaisseau gauche
        mask[18:26, 26:34] = 1  # vaisseau droit

        decoded_image = self._decode(encode_mask_png_base64(mask, width=40, height=40))

        assert decoded_image[3:5, 1:3].max() == 0  # le bruit n'est pas dessine
        assert decoded_image[18:26, 10:18].max() == 255
        assert decoded_image[18:26, 26:34].max() == 255
