import logging
import threading
from collections.abc import Sequence
from typing import Any, cast

import numpy as np
from numpy.typing import NDArray
from tensorflow.keras.models import load_model

logger = logging.getLogger("ai_api")


class StenosisModel:
    """Wraps the U-Net model: loading and binary mask prediction."""

    def __init__(self, model_path: str, threshold: float):
        self._threshold = threshold
        self._model = self._load(model_path)
        # Keras predict is not thread-safe and FastAPI runs sync routes in a threadpool, so
        # two concurrent requests would otherwise hit the same model.
        # ponytail: serialises inference, which a loopback single-client service can afford.
        self._lock = threading.Lock()

    @staticmethod
    def _load(model_path: str) -> Any | None:
        # compile=False: inference uses no optimiser, loss or metric. Training compiles
        # its own in training/train.py.
        try:
            model = load_model(model_path, compile=False)
            logger.info("Model %s loaded", model_path)
            return model
        except Exception:
            logger.exception("Failed to load model %s", model_path)
            return None

    @property
    def is_loaded(self) -> bool:
        return self._model is not None

    def predict_masks(self, images: Sequence[NDArray[Any]], width: int, height: int) -> NDArray[Any]:
        """Binary masks (0/1) for already preprocessed slices, in one inference call.

        One call per slice paid the Keras call overhead once per slice, which dominated
        a 60-slice series.
        """
        if self._model is None:
            raise RuntimeError("Model not loaded: check is_loaded before predict_masks.")

        batch = np.stack(images).reshape(len(images), height, width, 1)
        with self._lock:
            predictions = self._model.predict(batch, verbose=0)
        return cast(NDArray[Any], (predictions > self._threshold).astype(np.uint8))
