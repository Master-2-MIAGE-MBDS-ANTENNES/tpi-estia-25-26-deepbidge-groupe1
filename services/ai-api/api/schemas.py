from typing import Annotated, Literal

from pydantic import BaseModel, Field

from domain.recommendation import Recommendation
from domain.stenosis import METHOD, SideMeasurement


class HealthResponse(BaseModel):
    status: str
    model_loaded: bool
    version: str = "2.1.0"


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
    symptomatic: bool | None = Field(
        default=None,
        description=(
            "Evenement neurologique homolateral recent. Absent : aucune regle "
            "symptomatique ne s'applique, la recommandation sera 'avis specialise requis'."
        ),
    )
    patient_age_years: int | None = Field(
        default=None, ge=0, le=130, description="Age du patient (PatientAge 0010,1010), en annees."
    )
    patient_sex: Literal["M", "F", "O"] | None = Field(
        default=None, description="Sexe du patient (PatientSex 0010,0040)."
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
    recommendation_left: Recommendation | None = Field(
        default=None, description="Conduite a tenir pour la carotide gauche, null si non mesuree."
    )
    recommendation_right: Recommendation | None = Field(
        default=None, description="Conduite a tenir pour la carotide droite, null si non mesuree."
    )
    processed_images: int
    areas_left_px2: list[float]
    areas_right_px2: list[float]
    masks: list[str]
    # Defaut litteral plutot que default_factory : pydantic le recopie par instance, et il
    # apparait dans le schema servi -- c'est ce qui prouve au client que le champ est toujours la.
    warnings: list[str] = []
    disclaimer: str = "Aide a la decision. Ne constitue pas un diagnostic."


class ErrorDetail(BaseModel):
    code: str
    message: str


class ErrorResponse(BaseModel):
    error: ErrorDetail
