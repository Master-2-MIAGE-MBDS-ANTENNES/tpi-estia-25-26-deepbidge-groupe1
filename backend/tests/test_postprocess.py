import base64

import cv2
import numpy as np
import pytest

from infrastructure.ml.postprocess import (
    contour_areas,
    encode_contours_png_base64,
    select_carotid_contours,
)

SIZE = 40
"""Test masks are square; the midline that decides the side is at SIZE / 2."""


def _areas(mask: np.ndarray) -> tuple[float, float]:
    return contour_areas(select_carotid_contours(mask), image_width=mask.shape[1])


def _encode(mask: np.ndarray, size: int) -> str:
    return encode_contours_png_base64(select_carotid_contours(mask), width=size, height=size)


class TestCarotidAreas:
    """The column index grows towards the patient's left, so a blob at a high column index
    is on the patient's LEFT and one at a low column index on the patient's right."""

    @staticmethod
    def _mask_with_two_blobs() -> np.ndarray:
        mask = np.zeros((SIZE, SIZE), dtype=np.uint8)
        mask[8:12, 4:8] = 1  # patient's right
        mask[8:12, 32:36] = 1  # patient's left
        return mask

    def test_no_contours_returns_zero(self) -> None:
        mask = np.zeros((SIZE, SIZE), dtype=np.uint8)

        assert _areas(mask) == (0.0, 0.0)

    def test_two_blobs_are_returned_in_patient_order(self) -> None:
        area_left, area_right = _areas(self._mask_with_two_blobs())

        assert area_left > 0
        assert area_right > 0
        assert area_left == pytest.approx(area_right)

    def test_the_patients_left_carotid_is_the_one_further_right_in_the_image(self) -> None:
        mask = np.zeros((SIZE, SIZE), dtype=np.uint8)
        mask[18:26, 4:12] = 1  # patient's right, small
        mask[18:30, 26:38] = 1  # patient's left, larger

        area_left, area_right = _areas(mask)

        assert area_left > area_right > 0

    def test_a_single_contour_is_attributed_to_its_own_side(self) -> None:
        # It used to land in "left" whatever its position, so a lone right carotid was
        # measured as the left one and the right came out unmeasurable.
        mask = np.zeros((SIZE, SIZE), dtype=np.uint8)
        mask[18:26, 4:12] = 1  # patient's right only

        area_left, area_right = _areas(mask)

        assert area_left == 0.0
        assert area_right > 0

    def test_a_side_holding_no_contour_stays_empty(self) -> None:
        # The failure #11 measured. Reporting the other side as zero makes it unmeasurable,
        # instead of a NASCET on two vessels of the same side that nothing signals. Nothing
        # is invented for a side the model left blank.
        mask = np.zeros((SIZE, SIZE), dtype=np.uint8)
        mask[8:16, 24:32] = 1
        mask[20:28, 30:38] = 1

        area_left, area_right = _areas(mask)

        assert area_left > 0
        assert area_right == 0.0

    def test_a_vessel_is_not_crowded_out_by_two_blobs_of_the_other_side(self) -> None:
        # Keeping the two largest overall measured the carotid and the jugular beside it,
        # and left the opposite carotid unmeasurable though it was plainly segmented.
        # 17.1% of test slices did this.
        mask = np.zeros((SIZE, SIZE), dtype=np.uint8)
        mask[6:18, 22:34] = 1  # patient's left, largest
        mask[20:31, 25:36] = 1  # patient's left again, second largest
        mask[18:24, 8:14] = 1  # patient's right, smaller but real

        area_left, area_right = _areas(mask)

        assert area_left > area_right > 0

    @staticmethod
    def _noisy_mask() -> np.ndarray:
        """A real mask: the two vessels, and noise further out than either of them."""
        mask = np.zeros((SIZE, SIZE), dtype=np.uint8)
        mask[3:5, 1:3] = 1  # noise
        mask[30:32, 4:6] = 1  # noise
        mask[18:26, 10:18] = 1  # patient's right vessel
        mask[18:26, 26:34] = 1  # patient's left vessel
        return mask

    def test_noise_is_not_measured(self) -> None:
        # Sorting used to be by abscissa: the two leftmost blobs were measured, meaning the
        # noise, and the carotids were ignored.
        area_left, area_right = _areas(self._noisy_mask())

        assert area_left == pytest.approx(area_right)
        assert area_left > 25  # the vessels (7x7 contour), not the noise (1x1)

    def test_keeps_the_largest_of_a_side_when_a_third_blob_is_bigger_than_noise(self) -> None:
        mask = np.zeros((SIZE, SIZE), dtype=np.uint8)
        mask[2:8, 2:8] = 1  # medium, discarded
        mask[18:30, 6:18] = 1  # largest, patient's right
        mask[18:28, 28:38] = 1  # second largest, patient's left

        area_left, area_right = _areas(mask)

        assert area_right > area_left > 0
        assert area_right == pytest.approx(
            cv2.contourArea(np.array([[[6, 18]], [[17, 18]], [[17, 29]], [[6, 29]]], dtype=np.int32))
        )


class TestEncodeContoursPngBase64:
    @staticmethod
    def _decode(encoded: str) -> np.ndarray:
        raw = base64.b64decode(encoded)
        return cv2.imdecode(np.frombuffer(raw, np.uint8), cv2.IMREAD_GRAYSCALE)

    def test_roundtrips_through_cv2(self) -> None:
        mask = np.zeros((10, 10), dtype=np.uint8)
        mask[2:5, 2:5] = 1

        decoded_image = self._decode(_encode(mask, size=10))

        assert decoded_image.shape == (10, 10)
        assert decoded_image.max() == 255
        assert decoded_image.min() == 0

    def test_shows_only_what_was_measured(self) -> None:
        # The raw mask showed dozens of blobs next to two numbers taken from two of them:
        # there was no way to judge whether the right vessels had been seen.
        mask = np.zeros((SIZE, SIZE), dtype=np.uint8)
        mask[3:5, 1:3] = 1  # noise
        mask[18:26, 10:18] = 1
        mask[18:26, 26:34] = 1

        decoded_image = self._decode(_encode(mask, size=SIZE))

        assert decoded_image[3:5, 1:3].max() == 0  # the noise is not drawn
        assert decoded_image[18:26, 10:18].max() == 255
        assert decoded_image[18:26, 26:34].max() == 255
