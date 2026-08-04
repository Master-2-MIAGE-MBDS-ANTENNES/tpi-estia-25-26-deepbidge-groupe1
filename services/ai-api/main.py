"""Point d'entree du service. Lancement local : poetry run python main.py
(ou poetry run uvicorn api.main:create_app --factory pour le rechargement a chaud)."""

import uvicorn

from api.main import create_app
from settings import load_settings

settings = load_settings()
app = create_app(settings)

if __name__ == "__main__":
    uvicorn.run(app, host=settings.host, port=settings.port)
