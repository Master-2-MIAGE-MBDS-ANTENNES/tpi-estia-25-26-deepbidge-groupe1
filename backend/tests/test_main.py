import base64
from pathlib import Path
from typing import Any

import pytest
from fastapi.testclient import TestClient

from config import Settings

SAMPLE_IMAGE = Path(__file__).parent / "fixtures" / "sample_slice.png"
PIXEL_SPACING_MM = [0.1, 0.1]
"""Spacing of a cropped cervical field, which is what the client sends.

At the 0.45 this used to carry, the fixture's 885 px described a 40 cm field and the
synthetic areas below came out as 15-30 mm lumens -- anatomically impossible, and only
visible once stenosis.py grew an upper bound.
"""


def _sample_image_b64() -> str:
    return base64.b64encode(SAMPLE_IMAGE.read_bytes()).decode("ascii")


def _payload(slices: int = 1) -> dict[str, Any]:
    return {"images": [_sample_image_b64()] * slices, "pixel_spacing_mm": PIXEL_SPACING_MM}


def test_health_reports_model_loaded(client: TestClient) -> None:
    response = client.get("/api/v2/health")

    assert response.status_code == 200
    data = response.json()
    assert data["status"] == "healthy"
    assert data["model_loaded"] is True


def test_detect_stenosis_reports_nascet_and_ecst_side_by_side(
    client: TestClient, monkeypatch: pytest.MonkeyPatch
) -> None:
    """Identical slices segment identically, so vary the areas to get a real lesion."""
    areas_per_slice = iter([(300.0, 300.0), (300.0, 80.0), (150.0, 300.0), (250.0, 300.0)])
    monkeypatch.setattr(
        "infrastructure.ml.segmenter.contour_areas", lambda _contours, _width: next(areas_per_slice)
    )

    response = client.post("/api/v2/detect-stenosis", json=_payload(slices=4))

    assert response.status_code == 200
    data = response.json()
    assert data["method"] == "nascet_ecst_lumen_equivalent_diameter_v2"
    assert data["processed_images"] == 4
    assert data["areas_left_px2"] == [300.0, 300.0, 150.0, 250.0]
    assert data["areas_right_px2"] == [300.0, 80.0, 300.0, 300.0]
    for side in ("left", "right"):
        measurement = data[side]
        assert measurement["nascet_percent"] > 0.0
        assert measurement["ecst_percent"] >= measurement["nascet_percent"]
        assert measurement["d_stenosis_mm"] > 0.0
        assert 0.0 < measurement["confidence"] <= 1.0
    assert len(data["masks"]) == 4
    assert data["disclaimer"]


def test_detect_stenosis_reports_the_unmeasurable_side_as_null_with_a_warning(
    client: TestClient, monkeypatch: pytest.MonkeyPatch
) -> None:
    areas_per_slice = iter([(300.0, 0.0), (80.0, 0.0), (300.0, 0.0)])
    monkeypatch.setattr(
        "infrastructure.ml.segmenter.contour_areas", lambda _contours, _width: next(areas_per_slice)
    )

    response = client.post("/api/v2/detect-stenosis", json=_payload(slices=3))

    assert response.status_code == 200
    data = response.json()
    assert data["left"] is not None
    assert data["right"] is None
    assert any("LUMEN_NOT_SEGMENTED" in warning for warning in data["warnings"])


def test_recommendation_follows_the_measured_side_and_the_patient_context(
    client: TestClient, monkeypatch: pytest.MonkeyPatch
) -> None:
    """Left at ~72% NASCET, right never segmented: one recommendation, one null."""
    areas_per_slice = iter([(1000.0, 0.0), (80.0, 0.0), (1000.0, 0.0)])
    monkeypatch.setattr(
        "infrastructure.ml.segmenter.contour_areas", lambda _contours, _width: next(areas_per_slice)
    )

    response = client.post(
        "/api/v2/detect-stenosis",
        json=_payload(slices=3) | {"symptomatic": True, "patient_age_years": 68, "patient_sex": "M"},
    )

    assert response.status_code == 200
    data = response.json()
    assert data["left"]["nascet_percent"] >= 70.0
    assert data["recommendation_left"]["rule_id"] == "nascet-ge-70-symptomatic"
    assert data["recommendation_left"]["rules_version"]
    assert data["recommendation_left"]["disclaimer"]
    assert data["recommendation_right"] is None


def test_recommendation_without_patient_context_asks_for_a_specialist(
    client: TestClient, monkeypatch: pytest.MonkeyPatch
) -> None:
    """Symptomatic status unknown: no rule applies, and none is assumed."""
    areas_per_slice = iter([(1000.0, 0.0), (80.0, 0.0), (1000.0, 0.0)])
    monkeypatch.setattr(
        "infrastructure.ml.segmenter.contour_areas", lambda _contours, _width: next(areas_per_slice)
    )

    response = client.post("/api/v2/detect-stenosis", json=_payload(slices=3))

    assert response.status_code == 200
    assert response.json()["recommendation_left"]["rule_id"] == "no-rule-matched"


def test_single_slice_cannot_yield_a_stenosis_degree(client: TestClient) -> None:
    """One slice has no reference calibre around the lesion: error, never 0%."""
    response = client.post("/api/v2/detect-stenosis", json=_payload())

    assert response.status_code == 422
    assert response.json()["error"]["code"] == "STENOSIS_NOT_MEASURABLE"


def test_detect_stenosis_requires_pixel_spacing(client: TestClient) -> None:
    response = client.post("/api/v2/detect-stenosis", json={"images": [_sample_image_b64()]})

    assert response.status_code == 422
    assert response.json()["error"]["code"] == "VALIDATION_ERROR"


@pytest.mark.parametrize("pixel_spacing_mm", [[0.45], [0.0, 0.45], [-0.45, 0.45], [0.45, 0.45, 0.6]])
def test_detect_stenosis_rejects_unusable_pixel_spacing(
    client: TestClient, pixel_spacing_mm: list[float]
) -> None:
    response = client.post(
        "/api/v2/detect-stenosis",
        json={"images": [_sample_image_b64()], "pixel_spacing_mm": pixel_spacing_mm},
    )

    assert response.status_code == 422
    assert response.json()["error"]["code"] == "VALIDATION_ERROR"


def test_detect_stenosis_rejects_empty_image_list(client: TestClient) -> None:
    response = client.post(
        "/api/v2/detect-stenosis", json={"images": [], "pixel_spacing_mm": PIXEL_SPACING_MM}
    )

    assert response.status_code == 422
    assert response.json()["error"]["code"] == "VALIDATION_ERROR"


def test_detect_stenosis_rejects_when_no_image_decodable(client: TestClient) -> None:
    response = client.post(
        "/api/v2/detect-stenosis",
        json={"images": ["not-valid-base64!!"], "pixel_spacing_mm": PIXEL_SPACING_MM},
    )

    assert response.status_code == 400
    body = response.json()
    assert body["error"]["code"] == "NO_IMAGE_PROVIDED"
    assert "not-valid-base64" not in body["error"]["message"]


def test_oversized_request_is_rejected(client: TestClient, settings: Settings) -> None:
    oversized_payload = b"x" * (settings.max_content_length_bytes + 1)

    response = client.post(
        "/api/v2/detect-stenosis",
        content=oversized_payload,
        headers={"content-type": "application/octet-stream"},
    )

    assert response.status_code == 413


def test_process_single_endpoint_no_longer_exists(client: TestClient) -> None:
    """Dropped in Phase 4: it had no consumer."""
    response = client.post("/api/process-single", json={})

    assert response.status_code == 404


def test_center_crop_endpoint_no_longer_exists(client: TestClient) -> None:
    """D1: cropping happens client-side, this endpoint never existed here."""
    response = client.post("/api/detect-stenosis-center", json={})

    assert response.status_code == 404


@pytest.mark.parametrize("path", ["/api/detect-stenosis", "/api/v1/detect-stenosis"])
def test_pre_v2_routes_no_longer_exist(client: TestClient, path: str) -> None:
    """V2 replaced the pixel heuristic: the old route is gone, not kept alongside."""
    response = client.post(path, json=_payload())

    assert response.status_code == 404
