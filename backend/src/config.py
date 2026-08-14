from typing import Annotated

from pydantic import field_validator
from pydantic_settings import BaseSettings, NoDecode, SettingsConfigDict


class Settings(BaseSettings):
    model_config = SettingsConfigDict(env_prefix="AI_API_")

    img_width: int = 256
    img_height: int = 256
    class_weight: float = 70.0
    threshold: float = 0.5
    # Relative to the process working directory (backend/ locally).
    model_path: str = "models/carotide_detector_v2.h5"
    # NoDecode disables pydantic-settings JSON decoding so the validator below
    # receives the raw "a, b" string.
    allowed_origins: Annotated[list[str], NoDecode] = []
    # Service en loopback : le cout d'une requete plus grosse est de la memoire, pas du
    # reseau. 128 Mio couvre la serie TSA complete la plus large mesuree (1400 coupes
    # ~94 Mio encodees) avec marge, sans jamais decimer une plage cervicale. Voir #45 /
    # docs/HISTORY.md pour la mesure.
    max_content_length_bytes: int = 128 * 1024 * 1024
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
