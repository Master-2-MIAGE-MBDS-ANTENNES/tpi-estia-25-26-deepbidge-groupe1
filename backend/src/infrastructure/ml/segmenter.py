"""Outgoing adapter: the segmentation port, wired to the TensorFlow U-Net.

Everything about pixels -- decoding, resizing, inference, areas, masks -- stops here. The
use case only ever sees areas and already encoded masks.
"""

from collections.abc import Sequence
from typing import Any

from numpy.typing import NDArray

from application.ports import CarotidSegmenter, SegmentedSeries
from config import Settings
from infrastructure.ml.model import StenosisModel
from infrastructure.ml.postprocess import (
    contour_areas,
    encode_contours_png_base64,
    select_carotid_contours,
)
from infrastructure.ml.preprocess import decode_base64_image, preprocess_image

BATCH_SLICES = 32
"""Slices per inference call. Bounds peak memory, which a whole 1400-slice series would not."""


class ModelNotLoadedError(Exception):
    """The model could not be loaded, so no segmentation is possible."""


class TensorFlowCarotidSegmenter(CarotidSegmenter):
    def __init__(self, model: StenosisModel, settings: Settings):
        self._model = model
        self._settings = settings

    def segment(self, images_b64: Sequence[str]) -> SegmentedSeries:
        if not self._model.is_loaded:
            raise ModelNotLoadedError

        width, height = self._settings.img_width, self._settings.img_height
        areas_left: list[float] = []
        areas_right: list[float] = []
        masks: list[str] = []
        undecodable: list[int] = []
        mask_scale = (1.0, 1.0)

        for start in range(0, len(images_b64), BATCH_SLICES):
            batch: list[NDArray[Any]] = []
            for offset, image_b64 in enumerate(images_b64[start : start + BATCH_SLICES]):
                try:
                    image = decode_base64_image(image_b64)
                except Exception:
                    # An unreadable slice does not cancel the series: it is named in the warnings.
                    undecodable.append(start + offset)
                    continue

                # Areas come out on the working grid, the caller's PixelSpacing describes the
                # slices sent.
                # ponytail: the last decoded slice sets the scale, one per slice if a series
                # ever mixes sizes.
                mask_scale = (image.shape[0] / height, image.shape[1] / width)
                batch.append(preprocess_image(image, width, height))

            if not batch:
                continue

            for mask in self._model.predict_masks(batch, width, height):
                contours = select_carotid_contours(mask)
                area_left, area_right = contour_areas(contours, width)
                areas_left.append(area_left)
                areas_right.append(area_right)
                masks.append(encode_contours_png_base64(contours, width, height))

        return SegmentedSeries(areas_left, areas_right, masks, undecodable, mask_scale)
