from fastapi import APIRouter, HTTPException, Request

from domain.stenosis import SideMeasurement, StenosisMeasurementError, measure_stenosis
from inference.postprocess import encode_mask_png_base64, extract_carotid_areas
from inference.preprocess import decode_base64_image, preprocess_image

from .schemas import DetectStenosisRequest, DetectStenosisResponse, HealthResponse

router = APIRouter(prefix="/api/v2")


@router.get("/health", response_model=HealthResponse)
def health_check(request: Request) -> HealthResponse:
    model = request.app.state.model
    return HealthResponse(status="healthy", model_loaded=model.is_loaded)


def _measure_side(
    side: str,
    areas_px2: list[float],
    pixel_spacing_mm: tuple[float, float],
    warnings: list[str],
) -> SideMeasurement | None:
    """None plus a named warning when unmeasurable -- never a silent 0%."""
    try:
        return measure_stenosis(areas_px2, pixel_spacing_mm)
    except StenosisMeasurementError as error:
        warnings.append(f"Carotide {side} non mesurable ({error.code}) : {error.message}")
        return None


@router.post("/detect-stenosis", response_model=DetectStenosisResponse)
def detect_stenosis(payload: DetectStenosisRequest, request: Request) -> DetectStenosisResponse:
    model = request.app.state.model
    settings = request.app.state.settings

    if not model.is_loaded:
        raise HTTPException(
            status_code=500,
            detail={"code": "MODEL_NOT_LOADED", "message": "Le modele n'a pas pu etre charge."},
        )

    warnings: list[str] = []
    images = []
    for index, image_b64 in enumerate(payload.images):
        try:
            images.append(decode_base64_image(image_b64))
        except Exception:
            warnings.append(f"Coupe {index} ignoree : decodage impossible.")

    if not images:
        raise HTTPException(
            status_code=400,
            detail={"code": "NO_IMAGE_PROVIDED", "message": "Aucune image valide trouvee."},
        )

    areas_left: list[float] = []
    areas_right: list[float] = []
    masks_b64: list[str] = []

    for img_array in images:
        processed = preprocess_image(img_array, settings.img_width, settings.img_height)
        binary_pred = model.predict_mask(processed, settings.img_width, settings.img_height)
        area_left, area_right = extract_carotid_areas(binary_pred)
        areas_left.append(area_left)
        areas_right.append(area_right)
        masks_b64.append(encode_mask_png_base64(binary_pred, settings.img_width, settings.img_height))

    row_mm, column_mm = payload.pixel_spacing_mm
    left = _measure_side("gauche", areas_left, (row_mm, column_mm), warnings)
    right = _measure_side("droite", areas_right, (row_mm, column_mm), warnings)

    if left is None and right is None:
        raise HTTPException(
            status_code=422,
            detail={
                "code": "STENOSIS_NOT_MEASURABLE",
                "message": "Aucune des deux carotides n'est mesurable sur cette serie.",
            },
        )

    return DetectStenosisResponse(
        left=left,
        right=right,
        processed_images=len(images),
        areas_left_px2=areas_left,
        areas_right_px2=areas_right,
        masks=masks_b64,
        warnings=warnings,
    )
