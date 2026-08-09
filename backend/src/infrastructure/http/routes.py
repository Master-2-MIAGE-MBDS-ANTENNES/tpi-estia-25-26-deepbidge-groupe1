"""Adaptateur entrant : traduit du HTTP vers le cas d'usage, et ses erreurs vers des codes.

Aucune regle metier ici. Si une decision se prend dans ce fichier, elle est au mauvais endroit.
"""

from fastapi import APIRouter, HTTPException, Request

from application.analyze_series import (
    AnalysisRequest,
    NoDecodableImageError,
    NoMeasurableCarotidError,
    analyze_series,
)
from infrastructure.ml.segmenter import ModelNotLoadedError

from .schemas import DetectStenosisRequest, DetectStenosisResponse, ErrorResponse, HealthResponse

router = APIRouter(prefix="/api/v2")

# Sans ca, le schema servi annoncerait le 422 par defaut de FastAPI (HTTPValidationError),
# que les gestionnaires d'erreurs ne renvoient jamais : le contrat et le service mentiraient
# chacun de leur cote. Les descriptions viennent de contracts/openapi.yaml.
ERROR_RESPONSES: dict[int | str, dict[str, object]] = {
    400: {"model": ErrorResponse, "description": "Requete invalide (aucune image decodable)"},
    413: {"model": ErrorResponse, "description": "Requete trop volumineuse"},
    422: {
        "model": ErrorResponse,
        "description": "Corps de requete hors schema ou aucune carotide mesurable.",
    },
    500: {"model": ErrorResponse, "description": "Erreur interne (modele non charge, echec d'inference)"},
}


@router.get("/health", response_model=HealthResponse)
def health_check(request: Request) -> HealthResponse:
    return HealthResponse(status="healthy", model_loaded=request.app.state.model.is_loaded)


@router.post("/detect-stenosis", response_model=DetectStenosisResponse, responses=ERROR_RESPONSES)
def detect_stenosis(payload: DetectStenosisRequest, request: Request) -> DetectStenosisResponse:
    row_mm, column_mm = payload.pixel_spacing_mm
    analysis = AnalysisRequest(
        images_b64=payload.images,
        pixel_spacing_mm=(row_mm, column_mm),
        symptomatic=payload.symptomatic,
        patient_age_years=payload.patient_age_years,
        patient_sex=payload.patient_sex,
    )

    try:
        result = analyze_series(analysis, request.app.state.segmenter, request.app.state.rules)
    except ModelNotLoadedError:
        raise HTTPException(
            status_code=500,
            detail={"code": "MODEL_NOT_LOADED", "message": "Le modele n'a pas pu etre charge."},
        ) from None
    except NoDecodableImageError:
        raise HTTPException(
            status_code=400,
            detail={"code": "NO_IMAGE_PROVIDED", "message": "Aucune image valide trouvee."},
        ) from None
    except NoMeasurableCarotidError:
        raise HTTPException(
            status_code=422,
            detail={
                "code": "STENOSIS_NOT_MEASURABLE",
                "message": "Aucune des deux carotides n'est mesurable sur cette serie.",
            },
        ) from None

    return DetectStenosisResponse(
        left=result.left,
        right=result.right,
        recommendation_left=result.recommendation_left,
        recommendation_right=result.recommendation_right,
        processed_images=result.processed_images,
        areas_left_px2=result.areas_left_px2,
        areas_right_px2=result.areas_right_px2,
        masks=result.masks,
        warnings=result.warnings,
    )
