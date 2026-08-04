"""Chargement et inference du modele U-Net de segmentation carotidienne."""

import logging
from collections.abc import Callable
from typing import Any, cast

import numpy as np
import tensorflow as tf
from numpy.typing import NDArray
from tensorflow.keras.models import load_model
from tensorflow.keras.optimizers import Adam

logger = logging.getLogger("ai_api")

# TensorFlow/Keras ne fournit pas de stubs types exploitables pour les tenseurs :
# Any est utilise deliberement ici plutot que de se battre contre des types absents.
Tensor = Any


class StenosisModel:
    """Encapsule le modele U-Net : chargement et prediction de masque binaire."""

    def __init__(self, model_path: str, threshold: float, class_weight: float = 70.0):
        self._threshold = threshold
        self._model = self._load(model_path, class_weight)

    @staticmethod
    def _weighted_binary_crossentropy(class_weight: float) -> Callable[[Tensor, Tensor], Tensor]:
        def loss(y_true: Tensor, y_pred: Tensor) -> Tensor:
            epsilon = tf.keras.backend.epsilon()
            y_pred = tf.clip_by_value(y_pred, epsilon, 1.0 - epsilon)
            bce = -(y_true * tf.math.log(y_pred) + (1.0 - y_true) * tf.math.log(1.0 - y_pred))
            weighted_bce = bce * (y_true * class_weight + (1.0 - y_true))
            return tf.reduce_mean(weighted_bce)

        return loss

    @staticmethod
    def _dice_coefficient(y_true: Tensor, y_pred: Tensor, smooth: float = 1.0) -> Tensor:
        y_true_f = tf.cast(tf.keras.backend.flatten(y_true), tf.float32)
        y_pred_f = tf.keras.backend.flatten(y_pred)
        intersection = tf.keras.backend.sum(y_true_f * y_pred_f)
        return (2.0 * intersection + smooth) / (
            tf.keras.backend.sum(y_true_f) + tf.keras.backend.sum(y_pred_f) + smooth
        )

    def _load(self, model_path: str, class_weight: float) -> Any | None:
        try:
            model = load_model(model_path, compile=False)
            model.compile(
                optimizer=Adam(learning_rate=0.0001),
                loss=self._weighted_binary_crossentropy(class_weight),
                metrics=["accuracy", self._dice_coefficient],
            )
            logger.info("Modele %s charge avec succes", model_path)
            return model
        except Exception:
            logger.exception("Erreur lors du chargement du modele %s", model_path)
            return None

    @property
    def is_loaded(self) -> bool:
        return self._model is not None

    def predict_mask(self, preprocessed_image: NDArray[Any], width: int, height: int) -> NDArray[Any]:
        """Predit le masque binaire (0/1) pour une image deja pretraitee (width x height)."""
        if self._model is None:
            raise RuntimeError("Le modele n'est pas charge : verifier is_loaded avant predict_mask.")
        input_img = preprocessed_image.reshape(1, height, width, 1)
        prediction = self._model.predict(input_img, verbose=0)[0]
        return cast(NDArray[Any], (prediction > self._threshold).astype(np.uint8))
