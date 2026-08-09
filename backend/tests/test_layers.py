"""Le sens des dependances est une regle, donc il est verifie.

Le domaine et le cas d'usage ne connaissent ni le web, ni le modele, ni les pixels. Sans ce
test, la regle ne tient qu'a la relecture -- et une seule ligne suffit a la perdre.
"""

import ast
from pathlib import Path

import pytest

SRC = Path(__file__).resolve().parents[1] / "src"
FORBIDDEN = {"fastapi", "starlette", "pydantic", "tensorflow", "keras", "cv2", "numpy", "PIL", "yaml"}
INNER_LAYERS = ["domain", "application"]


def imported_roots(module: Path) -> set[str]:
    tree = ast.parse(module.read_text(encoding="utf-8"))
    roots: set[str] = set()
    for node in ast.walk(tree):
        if isinstance(node, ast.Import):
            roots.update(alias.name.split(".")[0] for alias in node.names)
        elif isinstance(node, ast.ImportFrom) and node.level == 0 and node.module:
            roots.add(node.module.split(".")[0])
    return roots


@pytest.mark.parametrize("layer", INNER_LAYERS)
def test_inner_layers_import_no_framework(layer: str) -> None:
    for module in (SRC / layer).rglob("*.py"):
        assert not (imported_roots(module) & FORBIDDEN), module


def test_domain_does_not_depend_on_application_or_infrastructure() -> None:
    for module in (SRC / "domain").rglob("*.py"):
        assert not (imported_roots(module) & {"application", "infrastructure", "config"}), module


def test_application_does_not_depend_on_infrastructure() -> None:
    """Le cas d'usage passe par ses ports ; c'est la racine de composition qui les branche."""
    for module in (SRC / "application").rglob("*.py"):
        assert "infrastructure" not in imported_roots(module), module
