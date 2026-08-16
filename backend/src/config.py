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
    # Loopback service: a bigger request costs memory, not network. 128 MiB covers the
    # widest full TSA series measured (1400 slices, ~94 MiB encoded) with margin, so a
    # cervical range never has to be decimated. Measurement in docs/HISTORY.md (#45).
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
