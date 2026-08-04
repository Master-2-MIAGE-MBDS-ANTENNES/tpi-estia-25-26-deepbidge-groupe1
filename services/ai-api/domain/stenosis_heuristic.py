"""Heuristique de stenose en pixels (methode `pixel_area_ratio_v1` du contrat).

Ce n'est ni NASCET ni ECST (Objectif O2, Phase 6 de DEEPBRIDGE_ARCHITECTURE_V2.md,
stretch) : aucune conversion en millimetres, PixelSpacing jamais utilise. Fonction
pure sans dependance IO malgre son statut provisoire, elle vit donc dans domain/
au meme titre que la future implementation clinique qui la remplacera.
"""

import numpy as np


def calculate_stenosis(areas_left: list[float], areas_right: list[float]) -> tuple[float, float]:
    if len(areas_left) == 0 or len(areas_right) == 0:
        return 0.0, 0.0

    a_left_max = max(areas_left)
    a_right_max = max(areas_right)

    if a_left_max == 0 or a_right_max == 0:
        return 0.0, 0.0

    stenosis_left = np.mean([1 - np.sqrt(a / a_left_max) for a in areas_left]) * 100
    stenosis_right = np.mean([1 - np.sqrt(a / a_right_max) for a in areas_right]) * 100

    return float(stenosis_left), float(stenosis_right)
