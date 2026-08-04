"""Modeles Pydantic des requetes/reponses. Doit rester synchronise avec
packages/contracts/openapi.yaml (source de verite du contrat, cf. README.md)."""

from typing import Literal

from pydantic import BaseModel, Field


class HealthResponse(BaseModel):
    status: str
    model_loaded: bool
    version: str = "1.0.0"


class DetectStenosisRequest(BaseModel):
    images: list[str] = Field(
        min_length=1, description="Coupes cervicales deja cadrees cote client, base64 (PNG/JPEG)."
    )


class DetectStenosisResponse(BaseModel):
    method: Literal["pixel_area_ratio_v1"] = "pixel_area_ratio_v1"
    stenosis_left_heuristic_percent: float
    stenosis_right_heuristic_percent: float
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
