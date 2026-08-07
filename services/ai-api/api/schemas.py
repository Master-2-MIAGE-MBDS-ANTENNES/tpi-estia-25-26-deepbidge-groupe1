from typing import Annotated, Literal

from pydantic import BaseModel, Field

from domain.stenosis import METHOD, SideMeasurement


class HealthResponse(BaseModel):
    status: str
    model_loaded: bool
    version: str = "2.0.0"


class DetectStenosisRequest(BaseModel):
    images: list[str] = Field(
        min_length=1, description="Coupes cervicales deja cadrees cote client, base64 (PNG/JPEG)."
    )
    pixel_spacing_mm: Annotated[list[Annotated[float, Field(gt=0.0)]], Field(min_length=2, max_length=2)] = (
        Field(
            description=(
                "PixelSpacing DICOM (0028,0030), [ligne, colonne] en mm. Obligatoire : sans "
                "echelle, aucune mesure clinique n'est possible (pas de repli sur les pixels)."
            )
        )
    )


class DetectStenosisResponse(BaseModel):
    # ponytail: the domain dataclass is the wire shape, no parallel DTO to keep in sync.
    method: Literal["nascet_ecst_lumen_equivalent_diameter_v2"] = METHOD
    left: SideMeasurement | None = Field(
        default=None, description="null si non mesurable ; le motif est dans warnings."
    )
    right: SideMeasurement | None = Field(
        default=None, description="null si non mesurable ; le motif est dans warnings."
    )
    processed_images: int
    areas_left_px2: list[float]
    areas_right_px2: list[float]
    masks: list[str]
    warnings: list[str] = Field(default_factory=list)
    disclaimer: str = "Aide a la decision. Ne constitue pas un diagnostic."


class ErrorDetail(BaseModel):
    code: str
    message: str


class ErrorResponse(BaseModel):
    error: ErrorDetail
