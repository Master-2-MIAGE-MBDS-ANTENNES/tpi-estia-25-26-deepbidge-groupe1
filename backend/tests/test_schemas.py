import pytest
from pydantic import ValidationError

from infrastructure.http.schemas import DetectStenosisRequest, ErrorDetail, ErrorResponse, HealthResponse


class TestDetectStenosisRequest:
    def test_requires_at_least_one_image(self) -> None:
        with pytest.raises(ValidationError):
            DetectStenosisRequest.model_validate({"images": []})

    def test_accepts_list_of_base64_strings(self) -> None:
        request = DetectStenosisRequest.model_validate(
            {"images": ["abc", "def"], "pixel_spacing_mm": [0.45, 0.45]}
        )

        assert request.images == ["abc", "def"]
        assert request.pixel_spacing_mm == [0.45, 0.45]

    def test_rejects_non_list_images(self) -> None:
        with pytest.raises(ValidationError):
            DetectStenosisRequest.model_validate({"images": "not-a-list", "pixel_spacing_mm": [0.45, 0.45]})

    def test_requires_pixel_spacing(self) -> None:
        with pytest.raises(ValidationError):
            DetectStenosisRequest.model_validate({"images": ["abc"]})


class TestResponseSchemas:
    def test_health_response_default_version(self) -> None:
        response = HealthResponse(status="healthy", model_loaded=True)

        assert response.version == "2.1.0"

    def test_error_response_carries_code_and_message(self) -> None:
        response = ErrorResponse(error=ErrorDetail(code="NO_IMAGE_PROVIDED", message="boom"))

        assert response.error.code == "NO_IMAGE_PROVIDED"
        assert response.error.message == "boom"
