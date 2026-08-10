"""Ce que le cas d'usage attend du monde exterieur, sans savoir qui le fournit.

Un seul port aujourd'hui : la segmentation. Il en vaut la peine parce qu'il a deux cotes
reels -- TensorFlow en production, un double en test. On n'en ajoutera pas d'autre tant
qu'il n'y aura pas, la aussi, deux implementations.
"""

from collections.abc import Sequence
from dataclasses import dataclass, field
from typing import Protocol


@dataclass(frozen=True)
class SegmentedSeries:
    """Sortie brute de la segmentation, en pixels : aucune conversion metier ici."""

    areas_left_px2: list[float]
    areas_right_px2: list[float]
    masks_png_b64: list[str]
    undecodable_indices: list[int] = field(default_factory=list)
    """Indices, dans les images recues, des coupes qui n'ont pas pu etre decodees."""

    mask_scale: tuple[float, float] = (1.0, 1.0)
    """Received-image pixels per mask pixel, [row, column].
    The areas above are counted on the mask grid: this is what puts PixelSpacing on that grid."""


class CarotidSegmenter(Protocol):
    def segment(self, images_b64: Sequence[str]) -> SegmentedSeries: ...
