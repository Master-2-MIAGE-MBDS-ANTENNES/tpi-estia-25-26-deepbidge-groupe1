"""Decodage et pretraitement des images en entree (fonctions pures, sans etat)."""

import base64
from io import BytesIO
from typing import Any

import cv2
import numpy as np
from numpy.typing import NDArray
from PIL import Image


def decode_base64_image(image_b64: str) -> NDArray[Any]:
    image_bytes = base64.b64decode(image_b64)
    return np.array(Image.open(BytesIO(image_bytes)))


def preprocess_image(image_array: NDArray[Any], width: int, height: int) -> NDArray[Any]:
    """Niveaux de gris, redimensionnement, normalisation et CLAHE."""
    if len(image_array.shape) == 3:
        image = cv2.cvtColor(image_array, cv2.COLOR_BGR2GRAY)
    else:
        image = image_array

    image = cv2.resize(image, (width, height))
    image = image / 255.0

    clahe = cv2.createCLAHE(clipLimit=2.0, tileGridSize=(8, 8))
    return clahe.apply((image * 255).astype(np.uint8)) / 255.0
