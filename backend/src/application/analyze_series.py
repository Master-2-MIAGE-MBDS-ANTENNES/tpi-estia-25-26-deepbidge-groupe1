"""Le cas d'usage : d'une serie cadree a une conduite a tenir par carotide.

Il ne connait ni HTTP ni TensorFlow. Les erreurs qu'il leve sont metier ; c'est
l'adaptateur entrant qui decide du code de statut a leur donner.
"""

from collections.abc import Sequence
from dataclasses import dataclass, field
from typing import Literal

from application.ports import CarotidSegmenter
from domain.recommendation import Recommendation, RuleTable, recommend
from domain.stenosis import SideMeasurement, StenosisMeasurementError, measure_stenosis


@dataclass(frozen=True)
class AnalysisRequest:
    images_b64: Sequence[str]
    pixel_spacing_mm: tuple[float, float]
    symptomatic: bool | None = None
    patient_age_years: int | None = None
    patient_sex: Literal["M", "F", "O"] | None = None


@dataclass(frozen=True)
class AnalysisResult:
    left: SideMeasurement | None
    right: SideMeasurement | None
    recommendation_left: Recommendation | None
    recommendation_right: Recommendation | None
    processed_images: int
    areas_left_px2: list[float]
    areas_right_px2: list[float]
    masks: list[str]
    warnings: list[str] = field(default_factory=list)


class NoDecodableImageError(Exception):
    """Aucune des coupes recues n'a pu etre decodee."""


class NoMeasurableCarotidError(Exception):
    """Les deux carotides sont non mesurables : il n'y a rien a recommander."""


def analyze_series(request: AnalysisRequest, segmenter: CarotidSegmenter, rules: RuleTable) -> AnalysisResult:
    segmented = segmenter.segment(request.images_b64)
    warnings = [f"Coupe {index} ignoree : decodage impossible." for index in segmented.undecodable_indices]

    processed = len(segmented.areas_left_px2)
    if processed == 0:
        raise NoDecodableImageError

    # Areas are counted on the mask grid, so the spacing of the slices sent has to follow it.
    row_mm, column_mm = request.pixel_spacing_mm
    row_scale, column_scale = segmented.mask_scale
    mask_spacing_mm = (row_mm * row_scale, column_mm * column_scale)

    left = _measure("gauche", segmented.areas_left_px2, mask_spacing_mm, warnings)
    right = _measure("droite", segmented.areas_right_px2, mask_spacing_mm, warnings)
    if left is None and right is None:
        raise NoMeasurableCarotidError

    return AnalysisResult(
        left=left,
        right=right,
        recommendation_left=_recommend(rules, left, request),
        recommendation_right=_recommend(rules, right, request),
        processed_images=processed,
        areas_left_px2=segmented.areas_left_px2,
        areas_right_px2=segmented.areas_right_px2,
        masks=segmented.masks_png_b64,
        warnings=warnings,
    )


def _measure(
    side: str, areas_px2: list[float], pixel_spacing_mm: tuple[float, float], warnings: list[str]
) -> SideMeasurement | None:
    """None plus un avertissement nomme quand c'est non mesurable -- jamais un 0 % silencieux."""
    try:
        return measure_stenosis(areas_px2, pixel_spacing_mm)
    except StenosisMeasurementError as error:
        warnings.append(f"Carotide {side} non mesurable ({error.code}) : {error.message}")
        return None


def _recommend(
    rules: RuleTable, measurement: SideMeasurement | None, request: AnalysisRequest
) -> Recommendation | None:
    """NASCET seul : les seuils de la table sont des seuils NASCET, ECST est toujours plus eleve."""
    if measurement is None:
        return None
    return recommend(
        rules,
        measurement.nascet_percent,
        symptomatic=request.symptomatic,
        age_years=request.patient_age_years,
        sex=request.patient_sex,
    )
