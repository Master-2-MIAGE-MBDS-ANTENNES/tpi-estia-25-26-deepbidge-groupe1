"""Configuration du service : variables d'environnement uniquement (plus de config.ini a
chemin relatif, cf. DEEPBRIDGE_ARCHITECTURE_V2.md Phase 4)."""

from typing import Annotated

from pydantic import field_validator
from pydantic_settings import BaseSettings, NoDecode, SettingsConfigDict


class Settings(BaseSettings):
    model_config = SettingsConfigDict(env_prefix="AI_API_")

    img_width: int = 256
    img_height: int = 256
    class_weight: float = 70.0
    threshold: float = 0.5
    # Chemin relatif au repertoire de lancement du process (services/ai-api/ en local).
    model_path: str = "../../models/carotide_detector_v2.h5"
    # NoDecode : desactive le decodage JSON par defaut de pydantic-settings pour les types
    # complexes, pour que le validateur ci-dessous recoive la chaine brute "a, b" telle quelle.
    allowed_origins: Annotated[list[str], NoDecode] = []
    max_content_length_bytes: int = 20 * 1024 * 1024
    host: str = "127.0.0.1"
    port: int = 8000

    @field_validator("allowed_origins", mode="before")
    @classmethod
    def _split_comma_separated(cls, value: object) -> object:
        if isinstance(value, str):
            return [origin.strip() for origin in value.split(",") if origin.strip()]
        return value


def load_settings() -> Settings:
    return Settings()
