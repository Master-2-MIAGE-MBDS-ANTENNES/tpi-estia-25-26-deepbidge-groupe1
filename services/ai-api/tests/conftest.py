"""Fixtures partagees. L'app FastAPI (avec le vrai modele U-Net) est chargee une seule fois
par session de tests : le chargement TensorFlow prend plusieurs secondes."""

from collections.abc import Iterator

import pytest
from fastapi.testclient import TestClient

from api.main import create_app
from settings import Settings, load_settings


@pytest.fixture(scope="session")
def settings() -> Settings:
    return load_settings()


@pytest.fixture(scope="session")
def client(settings: Settings) -> Iterator[TestClient]:
    app = create_app(settings)
    with TestClient(app) as test_client:
        yield test_client
