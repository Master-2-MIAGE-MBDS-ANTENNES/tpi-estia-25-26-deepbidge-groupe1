"""Plus de config.ini a chemin relatif (Phase 4) : tout vient des variables d'environnement,
prefixees AI_API_."""

from settings import load_settings


class TestLoadSettings:
    def test_default_image_and_model_config(self) -> None:
        settings = load_settings()

        assert settings.img_width == 256
        assert settings.img_height == 256
        assert settings.class_weight == 70.0
        assert settings.threshold == 0.5

    def test_default_host_is_localhost_only(self) -> None:
        settings = load_settings()

        assert settings.host == "127.0.0.1"

    def test_default_allowed_origins_is_empty(self) -> None:
        settings = load_settings()

        assert settings.allowed_origins == []

    def test_allowed_origins_parsed_from_env(self, monkeypatch) -> None:
        monkeypatch.setenv("AI_API_ALLOWED_ORIGINS", "http://localhost:3000, http://example.com")

        settings = load_settings()

        assert settings.allowed_origins == ["http://localhost:3000", "http://example.com"]

    def test_port_parsed_as_int_from_env(self, monkeypatch) -> None:
        monkeypatch.setenv("AI_API_PORT", "9000")

        settings = load_settings()

        assert settings.port == 9000

    def test_model_path_overridable_from_env(self, monkeypatch) -> None:
        monkeypatch.setenv("AI_API_MODEL_PATH", "/app/models/carotide_detector_v2.h5")

        settings = load_settings()

        assert settings.model_path == "/app/models/carotide_detector_v2.h5"
