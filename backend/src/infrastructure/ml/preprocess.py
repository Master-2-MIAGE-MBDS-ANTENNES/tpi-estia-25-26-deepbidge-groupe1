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
    """Grayscale, resize, CLAHE, normalised to 0..1 as float32 (the model's input dtype)."""
    if image_array.ndim == 3:
        image = cv2.cvtColor(image_array, cv2.COLOR_BGR2GRAY)
    else:
        image = image_array

    resized = cv2.resize(image, (width, height)).astype(np.uint8)
    clahe = cv2.createCLAHE(clipLimit=2.0, tileGridSize=(8, 8))
    return (clahe.apply(resized) / 255.0).astype(np.float32)
