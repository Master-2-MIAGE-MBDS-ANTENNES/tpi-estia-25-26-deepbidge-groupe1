"""Le schema servi doit correspondre a packages/contracts/openapi.yaml (decision D3).

Comparaison ciblee, pas egalite stricte : descriptions, exemples et traductions de
`nullable` divergent legitimement entre un YAML ecrit a la main et un schema genere par
Pydantic. Ce qui doit correspondre, c'est ce sur quoi un client se casse : les chemins, les
methodes, les noms de proprietes et la presence garantie des champs.
"""

from pathlib import Path
from typing import Any

import pytest
import yaml
from fastapi.testclient import TestClient

CONTRACT_PATH = Path(__file__).resolve().parents[3] / "packages" / "contracts" / "openapi.yaml"

PAYLOAD_SCHEMAS = [
    "DetectStenosisRequest",
    "DetectStenosisResponse",
    "SideMeasurement",
    "Recommendation",
    "HealthResponse",
    "ErrorResponse",
]


@pytest.fixture(scope="session")
def contract() -> dict[str, Any]:
    return yaml.safe_load(CONTRACT_PATH.read_text(encoding="utf-8"))


@pytest.fixture(scope="session")
def served(client: TestClient) -> dict[str, Any]:
    response = client.get("/openapi.json")
    assert response.status_code == 200
    return response.json()


def schema_of(document: dict[str, Any], name: str) -> dict[str, Any]:
    schemas = document["components"]["schemas"]
    assert name in schemas, f"{name} absent du document"
    return schemas[name]


class TestPaths:
    def test_same_paths(self, served: dict[str, Any], contract: dict[str, Any]) -> None:
        assert set(served["paths"]) == set(contract["paths"])

    def test_same_methods_per_path(self, served: dict[str, Any], contract: dict[str, Any]) -> None:
        for path, operations in contract["paths"].items():
            assert set(served["paths"][path]) == set(operations), path

    def test_same_version(self, served: dict[str, Any], contract: dict[str, Any]) -> None:
        assert served["info"]["version"] == contract["info"]["version"]

    def test_same_status_codes(self, served: dict[str, Any], contract: dict[str, Any]) -> None:
        for path, operations in contract["paths"].items():
            for method, operation in operations.items():
                served_codes = set(served["paths"][path][method]["responses"])
                assert set(operation["responses"]) == served_codes, f"{method} {path}"


class TestPayloadShapes:
    @pytest.mark.parametrize("name", PAYLOAD_SCHEMAS)
    def test_same_property_names(self, served: dict[str, Any], contract: dict[str, Any], name: str) -> None:
        assert set(schema_of(served, name).get("properties", {})) == set(
            schema_of(contract, name).get("properties", {})
        )

    def test_request_required_fields_match_exactly(
        self, served: dict[str, Any], contract: dict[str, Any]
    ) -> None:
        """En entree, `required` est une contrainte : le service doit rejeter ce que le contrat rejette."""
        for name in ("DetectStenosisRequest",):
            assert set(schema_of(served, name).get("required", [])) == set(
                schema_of(contract, name).get("required", [])
            ), name

    @pytest.mark.parametrize(
        "name", ["DetectStenosisResponse", "SideMeasurement", "Recommendation", "HealthResponse"]
    )
    def test_response_required_fields_are_always_sent(
        self, served: dict[str, Any], contract: dict[str, Any], name: str
    ) -> None:
        """En sortie, `required` promet au client que le champ est toujours la.

        Cote Pydantic un champ peut tenir cette promesse de deux facons : etre obligatoire,
        ou porter une valeur par defaut (il est alors toujours serialise). Les deux passent ;
        un champ optionnel sans defaut, non.
        """
        served_schema = schema_of(served, name)
        properties = served_schema.get("properties", {})
        guaranteed = set(served_schema.get("required", [])) | {
            field for field, spec in properties.items() if "default" in spec
        }
        promised = set(schema_of(contract, name).get("required", []))
        assert promised <= guaranteed, f"{name} : {promised - guaranteed} promis par le contrat, pas garantis"
