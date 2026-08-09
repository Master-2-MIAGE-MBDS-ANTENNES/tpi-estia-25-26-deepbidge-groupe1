from collections.abc import Iterator

import pytest
from fastapi.testclient import TestClient

from config import Settings, load_settings
from infrastructure.http.app import create_app


@pytest.fixture(scope="session")
def settings() -> Settings:
    return load_settings()


@pytest.fixture(scope="session")
def client(settings: Settings) -> Iterator[TestClient]:
    app = create_app(settings)
    with TestClient(app) as test_client:
        yield test_client
