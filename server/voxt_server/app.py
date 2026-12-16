"""HTTP API. OpenAI 호환 `POST /v1/audio/transcriptions`, `GET /health`, 원격 모드의 `POST /v1/pair`."""

from __future__ import annotations

import hmac
import logging
from typing import Protocol

from pydantic import BaseModel

import numpy as np
from fastapi import FastAPI, File, Form, Request, UploadFile
from fastapi.exceptions import RequestValidationError
from fastapi.responses import JSONResponse, PlainTextResponse
from starlette.exceptions import HTTPException as StarletteHTTPException
from starlette.formparsers import MultiPartParser
from starlette.types import ASGIApp, Receive, Scope, Send

from . import LANGUAGES, SAMPLE_RATE, TRANSCRIPT_MODES, __version__
from .audio import AudioDecodeError, decode_audio
from .engine import Transcription
from .pairing import PairingError, StateDir

log = logging.getLogger("voxt.app")

# 5분 16kHz mono PCM16 WAV는 약 9.6MB
DEFAULT_MAX_BODY = 16 * 1024 * 1024
MIN_SAMPLES = SAMPLE_RATE // 10  # 0.1초 미만은 모델을 돌리지 않는다


class Engine(Protocol):
    status: str

    def transcribe(self, audio: np.ndarray, language: str, mode: str) -> Transcription: ...

    def health(self) -> dict: ...


def error_body(status: int, message: str, type_: str) -> dict:
    return {"error": {"message": message, "type": type_, "code": status}}


PAIR_PATH = "/v1/pair"
PAIR_MAX_BODY = 4096


class GateMiddleware:
    """모든 요청의 토큰을 확인하고, 본문을 읽기 전에 크기를 제한한다.

    통과하는 토큰: `token`(VOXT_TOKEN, 로컬 모드의 실행별 토큰) 또는 `state`에 등록된 기기 토큰.
    둘 다 없으면 토큰을 확인하지 않는다 (--no-auth). `state`가 있으면 `POST /v1/pair`만 토큰 없이 받는다.
    """

    def __init__(self, app: ASGIApp, token: str | None, max_body: int, state: StateDir | None = None):
        self.app = app
        self.expected = None if token is None else f"Bearer {token}".encode()
        self.state = state
        self.max_body = max_body

    def _authorized(self, auth: bytes) -> bool:
        if self.expected is not None and hmac.compare_digest(auth, self.expected):
            return True
        if self.state is not None and auth.startswith(b"Bearer "):
            try:
                return self.state.verify(auth[7:].decode("ascii")) is not None
            except UnicodeDecodeError:
                return False
        return False

    async def __call__(self, scope: Scope, receive: Receive, send: Send) -> None:
        if scope["type"] != "http":
            await self.app(scope, receive, send)
            return
        headers = dict(scope["headers"])
        pairing = self.state is not None and scope["method"] == "POST" and scope["path"] == PAIR_PATH
        max_body = PAIR_MAX_BODY if pairing else self.max_body
        if (self.expected is not None or self.state is not None) and not pairing:
            if not self._authorized(headers.get(b"authorization", b"")):
                await self._reject(scope, receive, send, 401, "토큰이 없거나 틀렸습니다.", "unauthorized")
                return
        if scope["method"] in ("POST", "PUT", "PATCH"):
            length = headers.get(b"content-length")
            if length is None:
                await self._reject(scope, receive, send, 411, "Content-Length가 필요합니다.", "length_required")
                return
            try:
                size = int(length)
            except ValueError:
                await self._reject(scope, receive, send, 400, "Content-Length가 잘못됐습니다.", "invalid_request_error")
                return
            if size > max_body:
                limit = f"{max_body // (1024 * 1024)}MB" if max_body >= 1024 * 1024 else f"{max_body}B"
                await self._reject(scope, receive, send, 413, f"요청이 너무 큽니다 (최대 {limit}).", "request_too_large")
                return
        await self.app(scope, receive, send)

    @staticmethod
    async def _reject(scope: Scope, receive: Receive, send: Send, status: int, message: str, type_: str) -> None:
        await JSONResponse(error_body(status, message, type_), status_code=status)(scope, receive, send)


class PairRequest(BaseModel):
    code: str
    device_name: str = ""
    previous_device_id: str = ""  # 다시 페어링하는 기기가 전에 받은 device_id. 옛 앱은 보내지 않는다


def create_app(engine: Engine, token: str | None, max_body: int = DEFAULT_MAX_BODY,
               state: StateDir | None = None, server_name: str | None = None) -> FastAPI:
    """`state`를 주면 원격 모드: 기기 토큰 인증과 `POST /v1/pair`를 켠다."""
    # 업로드 파일이 디스크 임시 파일로 넘어가지 않도록, 스풀 기준을 요청 크기 제한보다 크게 둔다
    MultiPartParser.spool_max_size = max(MultiPartParser.spool_max_size, max_body + 1024 * 1024)

    app = FastAPI(title="voxt", version=__version__, docs_url=None, redoc_url=None, openapi_url=None)
    app.add_middleware(GateMiddleware, token=token, max_body=max_body, state=state)

    @app.exception_handler(StarletteHTTPException)
    async def http_error(_: Request, exc: StarletteHTTPException) -> JSONResponse:
        return JSONResponse(error_body(exc.status_code, str(exc.detail), "invalid_request_error"),
                            status_code=exc.status_code)

    @app.exception_handler(RequestValidationError)
    async def validation_error(_: Request, exc: RequestValidationError) -> JSONResponse:
        fields = ", ".join(".".join(str(p) for p in err.get("loc", [])[1:]) or "?" for err in exc.errors())
        return JSONResponse(error_body(400, f"요청 형식이 잘못됐습니다: {fields}", "invalid_request_error"), status_code=400)

    server_id = state.server_id() if state is not None else None

    @app.get("/health")
    def health() -> dict:
        body = {**engine.health(), "version": __version__}
        if state is not None:
            body.update(server_id=server_id, server_name=server_name)
        return body

    if state is not None:
        @app.post(PAIR_PATH)
        def pair(body: PairRequest):
            try:
                token_, device = state.pair(body.code, body.device_name, body.previous_device_id)
            except PairingError as e:
                log.warning("페어링 거부: %s", e.type)
                return JSONResponse(error_body(e.status, str(e), e.type), e.status)
            log.info("페어링 완료: %s (%s)", device.name, device.id)
            return {"token": token_, "device_id": device.id, "server_id": server_id, "server_name": server_name}

    @app.post("/v1/audio/transcriptions")
    def transcriptions(
        request: Request,
        file: UploadFile = File(...),
        model: str | None = Form(None),  # OpenAI 호환용. 서버는 로딩된 모델 하나만 쓴다
        language: str = Form("auto"),
        transcript_mode: str = Form("clean"),
        response_format: str = Form("json"),
    ):
        request_id = request.headers.get("x-request-id", "-")
        language = (language or "auto").strip().lower()
        if language != "auto" and language not in LANGUAGES:
            return JSONResponse(error_body(400, f"지원하지 않는 language: {language}", "invalid_request_error"), 400)
        if transcript_mode not in TRANSCRIPT_MODES:
            return JSONResponse(error_body(400, f"transcript_mode는 clean 또는 verbatim: {transcript_mode}",
                                           "invalid_request_error"), 400)
        if response_format not in ("json", "verbose_json", "text"):
            return JSONResponse(error_body(400, f"지원하지 않는 response_format: {response_format}",
                                           "invalid_request_error"), 400)
        if engine.status != "ready":
            return JSONResponse(error_body(503, f"모델이 준비되지 않았습니다 ({engine.status}).", "model_not_ready"), 503)

        try:
            audio = decode_audio(file.file.read())
        except AudioDecodeError as e:
            return JSONResponse(error_body(400, str(e), "invalid_audio"), 400)
        duration = len(audio) / SAMPLE_RATE

        if len(audio) < MIN_SAMPLES:
            result = Transcription(text="", processing_s=0.0)
        else:
            result = engine.transcribe(audio, language, transcript_mode)
        # 받아쓴 내용은 로그에 남기지 않는다
        log.info("요청 %s: 오디오 %.1f초, 처리 %.2f초, language=%s, mode=%s, %d자",
                 request_id, duration, result.processing_s, language, transcript_mode, len(result.text))

        headers = {"x-request-id": request_id}
        if response_format == "text":
            return PlainTextResponse(result.text, headers=headers)
        return JSONResponse({
            "text": result.text,
            "duration": round(duration, 2),
            "language": language,
            "transcript_mode": transcript_mode,
            "model": engine.health().get("model"),
            "processing_ms": round(result.processing_s * 1000),
        }, headers=headers)

    return app
