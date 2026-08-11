import base64
from typing import Any

import cv2
import numpy as np
from numpy.typing import NDArray


def select_carotid_contours(mask: NDArray[Any]) -> list[NDArray[Any]]:
    """Les deux plus grands contours du masque, rendus dans l'ordre gauche puis droite.

    Le tri par aire est ce qui ecarte le bruit. Un masque reel ne porte pas deux taches
    mais des dizaines ; prendre les deux plus a gauche revient a mesurer deux taches du
    meme cote du patient, ou deux artefacts du bord de l'image.
    """
    flat = np.squeeze(mask)
    _, thresh = cv2.threshold((flat * 255).astype(np.uint8), 127, 255, cv2.THRESH_BINARY)
    contours, _ = cv2.findContours(thresh, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)

    shapes = []
    for contour in contours:
        moments = cv2.moments(contour)
        if moments["m00"] != 0:
            centre_x = moments["m10"] / moments["m00"]
            shapes.append((cv2.contourArea(contour), centre_x, contour))

    # D'abord les deux plus grandes, ensuite seulement l'ordre anatomique.
    shapes.sort(key=lambda shape: shape[0], reverse=True)
    kept = sorted(shapes[:2], key=lambda shape: shape[1])
    return [contour for _, _, contour in kept]


def extract_carotid_areas(mask: NDArray[Any]) -> tuple[float, float]:
    """Aires (px^2) des deux carotides retenues, gauche puis droite."""
    areas = [float(cv2.contourArea(contour)) for contour in select_carotid_contours(mask)]

    if len(areas) >= 2:
        return areas[0], areas[1]
    if len(areas) == 1:
        return areas[0], 0.0
    return 0.0, 0.0


def encode_mask_png_base64(mask: NDArray[Any], width: int, height: int) -> str:
    """Le masque reduit aux deux contours retenus : l'image montre ce qui a ete mesure.

    Renvoyer le masque brut affichait des dizaines de taches a cote de deux chiffres
    issus de deux d'entre elles, sans jamais dire lesquelles. Un clinicien ne pouvait
    donc pas juger si le logiciel regardait les bons vaisseaux.
    """
    retained = np.zeros((height, width), dtype=np.uint8)
    cv2.drawContours(retained, select_carotid_contours(mask), -1, 255, thickness=cv2.FILLED)
    _, buffer = cv2.imencode(".png", retained)
    return base64.b64encode(buffer).decode("utf-8")
