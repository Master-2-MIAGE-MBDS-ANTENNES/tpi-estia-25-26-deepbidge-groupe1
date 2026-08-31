import logging
from collections.abc import AsyncIterator, Awaitable, Callable
from contextlib import asynccontextmanager
from pathlib import Path

import yaml
from fastapi import FastAPI, HTTPException, Request, Response
from fastapi.exceptions import RequestValidationError
from fastapi.middleware.cors import CORSMiddleware
from fastapi.responses import JSONResponse

from config import Settings, load_settings
from domain.recommendation import parse_rule_table
from infrastructure.ml.model import StenosisModel
from infrastructure.ml.segmenter import TensorFlowCarotidSegmenter

from .routes import router
from .schemas import ErrorDetail, ErrorResponse

logging.basicConfig(level=logging.INFO)
logger = logging.getLogger("ai_api")

RULES_PATH = Path(__file__).resolve().parents[2] / "domain" / "rules.yaml"
"""Shipped next to the code, not resolved from the working directory."""


def _error_response(status_code: int, code: str, message: str) -> JSONResponse:
    body = ErrorResponse(error=ErrorDetail(code=code, message=message))
    return JSONResponse(status_code=status_code, content=body.model_dump())


def create_app(settings: Settings | None = None) -> FastAPI:
    settings = settings or load_settings()

    # A malformed rule table fails the startup: better no service at all than a service
    # handing out untraceable recommendations.
    rules = parse_rule_table(yaml.safe_load(RULES_PATH.read_text(encoding="utf-8")))

    @asynccontextmanager
    async def lifespan(app: FastAPI) -> AsyncIterator[None]:
        app.state.settings = settings
        app.state.rules = rules
        app.state.model = StenosisModel(settings.model_path, threshold=settings.threshold)
        # Composition root: the only place that knows which adapter fills the port.
        app.state.segmenter = TensorFlowCarotidSegmenter(app.state.model, settings)
        if not app.state.model.is_loaded:
            logger.error(
                "Model %s failed to load: /api/v2/detect-stenosis will return 500.",
                settings.model_path,
            )
        yield

    app = FastAPI(
        title="DeepBridge AI API",
        version="2.2.0",
        lifespan=lifespan,
        docs_url="/docs",
        redoc_url="/redoc",
        openapi_url="/openapi.json",
    )

    if settings.allowed_origins:
        app.add_middleware(
            CORSMiddleware,
            allow_origins=settings.allowed_origins,
            allow_methods=["GET", "POST"],
            allow_headers=["*"],
        )
    else:
        logger.warning("AI_API_ALLOWED_ORIGINS unset: CORS disabled, no browser origin can call the API.")

    @app.middleware("http")
    async def limit_request_size(
        request: Request, call_next: Callable[[Request], Awaitable[Response]]
    ) -> Response:
        content_length = request.headers.get("content-length")
        if content_length is not None and int(content_length) > settings.max_content_length_bytes:
            return _error_response(413, "REQUEST_TOO_LARGE", "Requete trop volumineuse.")
        return await call_next(request)

    @app.exception_handler(HTTPException)
    async def http_exception_handler(_request: Request, exc: HTTPException) -> JSONResponse:
        if isinstance(exc.detail, dict) and "code" in exc.detail and "message" in exc.detail:
            return _error_response(exc.status_code, exc.detail["code"], exc.detail["message"])
        return _error_response(exc.status_code, "HTTP_ERROR", str(exc.detail))

    @app.exception_handler(RequestValidationError)
    async def validation_exception_handler(_request: Request, exc: RequestValidationError) -> JSONResponse:
        return _error_response(422, "VALIDATION_ERROR", "Corps de requete invalide.")

    @app.exception_handler(Exception)
    async def unhandled_exception_handler(_request: Request, exc: Exception) -> JSONResponse:
        logger.exception(exc)
        return _error_response(
            500, "INTERNAL_ERROR", "Une erreur interne est survenue lors du traitement de la requete."
        )

    app.include_router(router)

    return app
