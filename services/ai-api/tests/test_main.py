"""Tests bout-en-bout via TestClient, sur le vrai modele U-Net (fixture session)."""

import base64
from pathlib import Path

from fastapi.testclient import TestClient

from settings import Settings

SAMPLE_IMAGE = Path(__file__).parent / "fixtures" / "sample_slice.png"


def _sample_image_b64() -> str:
    return base64.b64encode(SAMPLE_IMAGE.read_bytes()).decode("ascii")


def test_health_reports_model_loaded(client: TestClient) -> None:
    response = client.get("/api/v1/health")

    assert response.status_code == 200
    data = response.json()
    assert data["status"] == "healthy"
    assert data["model_loaded"] is True


def test_detect_stenosis_with_real_image_matches_known_result(client: TestClient) -> None:
    response = client.post("/api/v1/detect-stenosis", json={"images": [_sample_image_b64()]})

    assert response.status_code == 200
    data = response.json()
    assert data["method"] == "pixel_area_ratio_v1"
    assert data["processed_images"] == 1
    assert data["areas_left_px2"] == [145.5]
    assert data["areas_right_px2"] == [134.0]
    # Une seule coupe : chaque aire egale son propre maximum, l'heuristique donne 0%.
    assert data["stenosis_left_heuristic_percent"] == 0.0
    assert data["stenosis_right_heuristic_percent"] == 0.0
    assert data["masks"]
    assert data["disclaimer"]


def test_detect_stenosis_rejects_empty_image_list(client: TestClient) -> None:
    response = client.post("/api/v1/detect-stenosis", json={"images": []})

    assert response.status_code == 422
    assert response.json()["error"]["code"] == "VALIDATION_ERROR"


def test_detect_stenosis_rejects_when_no_image_decodable(client: TestClient) -> None:
    response = client.post("/api/v1/detect-stenosis", json={"images": ["not-valid-base64!!"]})

    assert response.status_code == 400
    body = response.json()
    assert body["error"]["code"] == "NO_IMAGE_PROVIDED"
    assert "not-valid-base64" not in body["error"]["message"]


def test_oversized_request_is_rejected(client: TestClient, settings: Settings) -> None:
    oversized_payload = b"x" * (settings.max_content_length_bytes + 1)

    response = client.post(
        "/api/v1/detect-stenosis",
        content=oversized_payload,
        headers={"content-type": "application/octet-stream"},
    )

    assert response.status_code == 413


def test_process_single_endpoint_no_longer_exists(client: TestClient) -> None:
    """Endpoint abandonne en Phase 4 : aucun consommateur (cf. packages/contracts/CHANGELOG.md)."""
    response = client.post("/api/process-single", json={})

    assert response.status_code == 404


def test_center_crop_endpoint_no_longer_exists(client: TestClient) -> None:
    """D1 : le crop se fait cote client, cet endpoint n'a jamais existe dans ce service."""
    response = client.post("/api/detect-stenosis-center", json={})

    assert response.status_code == 404


def test_unversioned_route_no_longer_exists(client: TestClient) -> None:
    response = client.post("/api/detect-stenosis", json={"images": []})

    assert response.status_code == 404
