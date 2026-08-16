"""What the use case expects from the outside world, without knowing who provides it.

One port today: segmentation. It earns its place because it has two real sides --
TensorFlow in production, a double in tests. No other port until there are, likewise, two
implementations.
"""

from collections.abc import Sequence
from dataclasses import dataclass, field
from typing import Protocol


@dataclass(frozen=True)
class SegmentedSeries:
    """Raw segmentation output, in pixels: no business conversion here."""

    areas_left_px2: list[float]
    areas_right_px2: list[float]
    masks_png_b64: list[str]
    undecodable_indices: list[int] = field(default_factory=list)
    """Indices, among the received images, of the slices that could not be decoded."""

    mask_scale: tuple[float, float] = (1.0, 1.0)
    """Received-image pixels per mask pixel, [row, column].
    The areas above are counted on the mask grid: this is what puts PixelSpacing on that grid."""


class CarotidSegmenter(Protocol):
    def segment(self, images_b64: Sequence[str]) -> SegmentedSeries: ...
