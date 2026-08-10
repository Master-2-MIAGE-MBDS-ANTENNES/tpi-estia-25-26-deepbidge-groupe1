"""Adaptateur sortant : le port de segmentation, branche sur le U-Net TensorFlow.

Tout ce qui touche aux pixels (decodage, redimensionnement, inference, aires, masques)
s'arrete ici. Le cas d'usage ne voit que des aires et des masques deja encodes.
"""

from collections.abc import Sequence

from application.ports import CarotidSegmenter, SegmentedSeries
from config import Settings
from infrastructure.ml.model import StenosisModel
from infrastructure.ml.postprocess import encode_mask_png_base64, extract_carotid_areas
from infrastructure.ml.preprocess import decode_base64_image, preprocess_image


class ModelNotLoadedError(Exception):
    """Le modele n'a pas pu etre charge : aucune segmentation n'est possible."""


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

        for index, image_b64 in enumerate(images_b64):
            try:
                image = decode_base64_image(image_b64)
            except Exception:
                # Une coupe illisible n'annule pas la serie : elle est nommee dans les avertissements.
                undecodable.append(index)
                continue

            # Areas come out on the working grid, the caller's PixelSpacing describes the slices sent.
            # ponytail: the last decoded slice sets the scale, one per slice if a series ever mixes sizes.
            mask_scale = (image.shape[0] / height, image.shape[1] / width)
            mask = self._model.predict_mask(preprocess_image(image, width, height), width, height)
            area_left, area_right = extract_carotid_areas(mask)
            areas_left.append(area_left)
            areas_right.append(area_right)
            masks.append(encode_mask_png_base64(mask, width, height))

        return SegmentedSeries(areas_left, areas_right, masks, undecodable, mask_scale)
