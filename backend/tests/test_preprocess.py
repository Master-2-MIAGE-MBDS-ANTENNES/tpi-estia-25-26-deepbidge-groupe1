import binascii

import numpy as np
import pytest

from infrastructure.ml.postprocess import encode_contours_png_base64, select_carotid_contours
from infrastructure.ml.preprocess import decode_base64_image, preprocess_image


class TestPreprocessImage:
    def test_output_shape_matches_target_dimensions(self) -> None:
        image = np.random.randint(0, 255, size=(64, 64), dtype=np.uint8)

        result = preprocess_image(image, width=32, height=16)

        assert result.shape == (16, 32)

    def test_output_is_normalised_between_zero_and_one(self) -> None:
        image = np.random.randint(0, 255, size=(32, 32), dtype=np.uint8)

        result = preprocess_image(image, width=32, height=32)

        assert result.min() >= 0.0
        assert result.max() <= 1.0

    def test_converts_color_image_to_grayscale(self) -> None:
        image = np.random.randint(0, 255, size=(32, 32, 3), dtype=np.uint8)

        result = preprocess_image(image, width=32, height=32)

        assert result.shape == (32, 32)


class TestDecodeBase64Image:
    def test_roundtrips_through_encode_contours_png_base64(self) -> None:
        mask = np.zeros((10, 10), dtype=np.uint8)
        mask[2:5, 2:5] = 1
        encoded = encode_contours_png_base64(select_carotid_contours(mask), width=10, height=10)

        decoded = decode_base64_image(encoded)

        assert decoded.shape == (10, 10)

    def test_raises_on_invalid_base64(self) -> None:
        with pytest.raises(binascii.Error):
            decode_base64_image("not-valid-base64!!")
