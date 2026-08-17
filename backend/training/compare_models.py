"""Scores v2 and v3 on the same held-out test set, and picks the decision threshold.

Issue #11 could not compute Dice for want of a ground truth. The annotation campaign
produced one, so the legacy model can finally be measured on the same slices as its
replacement -- the only comparison that settles whether v3 replaces v2.

The threshold is swept on **validation**, never on test: tuning on the held-out set
would turn the last honest measurement into a flattering one. Test is then read once,
at the threshold validation chose.

    backend/.venv/Scripts/python backend/training/compare_models.py
    backend/.venv/Scripts/python backend/training/compare_models.py --self-check

Only aggregates are printed: no patient identifier, no image, ever.
"""

import argparse
import sys
from pathlib import Path
from typing import Any

import numpy as np
import tensorflow as tf
from numpy.typing import NDArray

sys.path.insert(0, str(Path(__file__).resolve().parent))

from train import DEFAULT_INPUT, ROOT, scores_at  # noqa: E402

SWEEP = [0.10, 0.20, 0.30, 0.40, 0.50, 0.60, 0.70, 0.80, 0.90, 0.95, 0.99]
"""Thresholds tried on validation. Coarse on purpose: a finer grid would fit its noise.
Runs past 0.9 because a 70x-weighted loss pushes the useful cut well above 0.5."""


def predict(model_path: Path, x: NDArray[Any]) -> NDArray[Any]:
    """Raw sigmoid output, uncompiled: the loss and metrics are irrelevant to scoring."""
    model = tf.keras.models.load_model(model_path, compile=False)
    return model.predict(x, verbose=0)


def best_threshold(y_true: NDArray[Any], y_pred: NDArray[Any]) -> tuple[float, float]:
    """The sweep threshold with the highest validation Dice, and that Dice."""
    ranked = [(scores_at(y_true, y_pred, t)["dice"], t) for t in SWEEP]
    dice, threshold = max(ranked)
    return threshold, dice


def self_check() -> None:
    """Asserts the sweep picks the threshold that actually maximises overlap."""
    truth = np.zeros((1, 4, 4, 1))
    truth[0, :2, :2, 0] = 1.0
    # Confident inside the lumen, hesitant outside: only a high threshold excludes the rest.
    pred = np.full((1, 4, 4, 1), 0.45)
    pred[0, :2, :2, 0] = 0.95
    threshold, dice = best_threshold(truth, pred)
    assert threshold > 0.45, threshold
    assert dice > 0.99, dice

    # A model right at every pixel scores 1 wherever the threshold splits 0 from 1.
    assert best_threshold(truth, truth)[1] > 0.99
    print("self-check ok")


def main() -> None:
    sys.stdout.reconfigure(errors="replace")  # cp1252 consoles
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input", type=Path, default=DEFAULT_INPUT)
    parser.add_argument(
        "--models",
        type=Path,
        nargs="+",
        default=[ROOT / "backend" / "models" / f"carotide_detector_v{n}.h5" for n in (2, 3)],
    )
    parser.add_argument("--self-check", action="store_true", help="verifie la logique, sans dataset")
    args = parser.parse_args()

    if args.self_check:
        self_check()
        return

    data = np.load(args.input)
    print(f"validation {len(data['validation_x'])} coupes, test {len(data['test_x'])} coupes\n")

    for path in args.models:
        if not path.exists():
            print(f"{path.name:26} absent")
            continue

        validation = predict(path, data["validation_x"])
        threshold, val_dice = best_threshold(data["validation_y"], validation)
        test = scores_at(data["test_y"], predict(path, data["test_x"]), threshold)
        print(f"{path.name}")
        print(
            "  Dice validation par seuil : "
            + "  ".join(
                f"{t:.2f}={scores_at(data['validation_y'], validation, t)['dice']:.3f}" for t in SWEEP
            )
        )
        print(f"  seuil retenu (validation) : {threshold:.2f}  Dice {val_dice:.3f}")
        print(
            f"  test                      : Dice {test['dice']:.3f}  IoU {test['iou']:.3f}  "
            f"{test['lumieres_manquees']} lumieres manquees sur {test['coupes']} coupes\n"
        )

    print("v2 n'est remplace que si v3 gagne sur le test.")


if __name__ == "__main__":
    main()
