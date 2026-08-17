"""Trains the carotid U-Net on reviewed annotations, and scores it on a held-out test set.

Replaces the model documented in docs/MODEL.md, whose annotations are lost and whose
masks are unusable. The architecture is kept -- 32/64/128/256 encoder, symmetric decoder
-- because nothing measured blames it: the legacy model failed for want of a trustworthy
ground truth, not for want of capacity. Changing both at once would leave neither
explained.

**The test set is scored once, at the end.** Dice and IoU on studies the model never saw
are the number issue #11 asked for and could not compute. Tuning against them would turn
the last honest measurement into another flattering one.

    backend/.venv/Scripts/python backend/training/train.py --epochs 40
    backend/.venv/Scripts/python backend/training/train.py --self-check

Writes backend/models/carotide_detector_v3.h5. The v2 file is left untouched: it is the
reference this model had to beat, and compare_models.py is what settles it.
"""

import argparse
import json
import sys
from pathlib import Path
from typing import Any

import numpy as np
import tensorflow as tf
from numpy.typing import NDArray
from tensorflow.keras import layers, models
from tensorflow.keras.optimizers import Adam

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "src"))

from config import load_settings  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_INPUT = ROOT / "data" / "dataset.npz"
DEFAULT_MODEL = ROOT / "backend" / "models" / "carotide_detector_v3.h5"
DEFAULT_REPORT = ROOT / "data" / "training-report.json"

SETTINGS = load_settings()
IMG_SIZE = SETTINGS.img_width
THRESHOLD = SETTINGS.threshold
CLASS_WEIGHT = SETTINGS.class_weight

LEARNING_RATE = 1e-4
DROPOUT = 0.1


def weighted_binary_crossentropy(class_weight: float) -> Any:
    """Positive pixels weighted up: a lumen is a fraction of a percent of the slice."""

    def loss(y_true: Any, y_pred: Any) -> Any:
        epsilon = tf.keras.backend.epsilon()
        y_pred = tf.clip_by_value(y_pred, epsilon, 1.0 - epsilon)
        bce = -(y_true * tf.math.log(y_pred) + (1.0 - y_true) * tf.math.log(1.0 - y_pred))
        return tf.reduce_mean(bce * (y_true * class_weight + (1.0 - y_true)))

    return loss


def dice_coefficient(y_true: Any, y_pred: Any, smooth: float = 1.0) -> Any:
    y_true_f = tf.cast(tf.keras.backend.flatten(y_true), tf.float32)
    y_pred_f = tf.keras.backend.flatten(y_pred)
    intersection = tf.keras.backend.sum(y_true_f * y_pred_f)
    return (2.0 * intersection + smooth) / (
        tf.keras.backend.sum(y_true_f) + tf.keras.backend.sum(y_pred_f) + smooth
    )


def build_unet(size: int = IMG_SIZE) -> Any:
    """The legacy architecture, rebuilt: 32/64/128/256 encoder, symmetric decoder."""

    def block(x: Any, filters: int) -> Any:
        x = layers.Conv2D(filters, 3, activation="relu", padding="same")(x)
        x = layers.Dropout(DROPOUT)(x)
        return layers.Conv2D(filters, 3, activation="relu", padding="same")(x)

    inputs = layers.Input((size, size, 1))
    c1 = block(inputs, 32)
    c2 = block(layers.MaxPooling2D()(c1), 64)
    c3 = block(layers.MaxPooling2D()(c2), 128)
    c4 = block(layers.MaxPooling2D()(c3), 256)

    u3 = block(layers.Concatenate()([layers.UpSampling2D()(c4), c3]), 128)
    u2 = block(layers.Concatenate()([layers.UpSampling2D()(u3), c2]), 64)
    u1 = block(layers.Concatenate()([layers.UpSampling2D()(u2), c1]), 32)

    return models.Model(inputs, layers.Conv2D(1, 1, activation="sigmoid")(u1))


def scores_at(y_true: NDArray[Any], y_pred: NDArray[Any], threshold: float) -> dict[str, float]:
    """Dice and IoU against the ground truth, per slice then averaged.

    Averaging per slice rather than over pooled pixels: a global ratio is dominated by
    the largest lumens, and every slice counts once in a stenosis measurement.
    """
    truth = y_true.reshape(len(y_true), -1) > 0.5
    predicted = y_pred.reshape(len(y_pred), -1) > threshold
    intersection = np.logical_and(truth, predicted).sum(axis=1).astype(np.float64)
    union = np.logical_or(truth, predicted).sum(axis=1).astype(np.float64)
    sizes = truth.sum(axis=1) + predicted.sum(axis=1)

    dice = np.where(sizes > 0, 2.0 * intersection / np.maximum(sizes, 1), 1.0)
    iou = np.where(union > 0, intersection / np.maximum(union, 1), 1.0)
    empty_predictions = int(((truth.sum(axis=1) > 0) & (predicted.sum(axis=1) == 0)).sum())
    return {
        "dice": float(dice.mean()),
        "iou": float(iou.mean()),
        "coupes": int(len(truth)),
        "lumieres_manquees": empty_predictions,
    }


def scores(y_true: NDArray[Any], y_pred: NDArray[Any]) -> dict[str, float]:
    """The scores at the threshold the service actually runs."""
    return scores_at(y_true, y_pred, THRESHOLD)


def self_check() -> None:
    """Asserts the metrics and the architecture. Run with --self-check, no dataset needed."""
    perfect = np.zeros((2, 8, 8, 1), np.float32)
    perfect[:, 2:5, 2:5] = 1.0
    result = scores(perfect, perfect)
    assert abs(result["dice"] - 1.0) < 1e-6, result
    assert abs(result["iou"] - 1.0) < 1e-6, result

    # No overlap at all must score zero, not a comforting fraction.
    missed = np.zeros((2, 8, 8, 1), np.float32)
    missed[:, 6:8, 6:8] = 1.0
    disjoint = scores(perfect, missed)
    assert disjoint["dice"] == 0.0 and disjoint["iou"] == 0.0, disjoint

    # A lumen predicted as empty is counted, not hidden inside an average.
    assert scores(perfect, np.zeros_like(perfect))["lumieres_manquees"] == 2

    model = build_unet(64)
    assert model.output_shape == (None, 64, 64, 1), model.output_shape
    print("self-check ok")


def main() -> None:
    sys.stdout.reconfigure(errors="replace")  # cp1252 consoles
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input", type=Path, default=DEFAULT_INPUT)
    parser.add_argument("--model", type=Path, default=DEFAULT_MODEL)
    parser.add_argument("--report", type=Path, default=DEFAULT_REPORT)
    parser.add_argument("--epochs", type=int, default=40)
    parser.add_argument("--batch-size", type=int, default=8)
    parser.add_argument("--self-check", action="store_true")
    args = parser.parse_args()

    if args.self_check:
        self_check()
        return
    if not args.input.exists():
        raise SystemExit(f"jeu absent : {args.input} -- lancer dataset.py d'abord")

    data = np.load(args.input)
    if len(data["train_x"]) == 0 or len(data["validation_x"]) == 0:
        raise SystemExit("train ou validation vide : annoter et relire plus d'etudes")

    model = build_unet()
    model.compile(
        optimizer=Adam(learning_rate=LEARNING_RATE),
        loss=weighted_binary_crossentropy(CLASS_WEIGHT),
        metrics=["accuracy", dice_coefficient],
    )
    print(f"train {len(data['train_x'])} coupes, validation {len(data['validation_x'])}")
    args.model.parent.mkdir(parents=True, exist_ok=True)

    model.fit(
        data["train_x"],
        data["train_y"],
        validation_data=(data["validation_x"], data["validation_y"]),
        epochs=args.epochs,
        batch_size=args.batch_size,
        callbacks=[
            # On the Dice, not the loss: a 70x-weighted crossentropy on a class covering
            # 0.1% of pixels rises as the model sharpens, while the overlap keeps improving.
            # Selecting on val_loss restored the weights of the worst epoch by Dice.
            tf.keras.callbacks.EarlyStopping(
                monitor="val_dice_coefficient", mode="max", patience=8, restore_best_weights=True
            ),
            # The best epoch on disk as soon as it happens: a night of CPU is too long to
            # stake on the process surviving to the final save.
            tf.keras.callbacks.ModelCheckpoint(
                args.model, monitor="val_dice_coefficient", mode="max", save_best_only=True
            ),
        ],
        verbose=2,
    )

    model.save(args.model)

    report: dict[str, Any] = {"train": len(data["train_x"]), "validation": len(data["validation_x"])}
    if len(data["test_x"]):
        report["test"] = scores(data["test_y"], model.predict(data["test_x"], verbose=0))
        print(
            f"test : Dice {report['test']['dice']:.3f}  IoU {report['test']['iou']:.3f}  "
            f"sur {report['test']['coupes']} coupes, {report['test']['lumieres_manquees']} lumieres manquees"
        )
    else:
        report["test"] = None
        print("aucune etude de test : le modele n'est pas evalue, il est seulement entraine")

    args.report.write_text(json.dumps(report, indent=1), encoding="utf-8")
    print(f"modele : {args.model}")
    print("comparer a v2 avec evaluate_model.py avant de remplacer quoi que ce soit")


if __name__ == "__main__":
    main()
