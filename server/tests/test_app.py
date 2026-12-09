import io
import tempfile

import numpy as np
import pytest
import soundfile as sf
from fastapi.testclient import TestClient

from voxt_server import SAMPLE_RATE
from voxt_server.app import create_app
from voxt_server.engine import Transcription

TOKEN = "test-token"
AUTH = {"Authorization": f"Bearer {TOKEN}"}


class FakeEngine:
    def __init__(self, status: str = "ready", text: str = "테스트 돌려줘"):
        self.status = status
        self.text = text
        self.calls: list[tuple[np.ndarray, str, str]] = []

    def transcribe(self, audio, language, mode):
        self.calls.append((audio, language, mode))
        return Transcription(text=self.text, processing_s=0.01)

    def health(self):
        return {"status": self.status, "model": "fake/model", "device": "cpu", "dtype": "float32",
                "load_s": None, "error": None}


def wav_bytes(seconds: float, sr: int = SAMPLE_RATE, channels: int = 1) -> bytes:
    n = int(seconds * sr)
    t = np.arange(n) / sr
    tone = (0.2 * np.sin(2 * np.pi * 440 * t)).astype(np.float32)
    data = np.stack([tone] * channels, axis=1)
    buf = io.BytesIO()
    sf.write(buf, data, sr, format="WAV", subtype="PCM_16")
    return buf.getvalue()


def client(engine=None, max_body=16 * 1024 * 1024) -> tuple[TestClient, FakeEngine]:
    engine = engine or FakeEngine()
    return TestClient(create_app(engine, token=TOKEN, max_body=max_body)), engine


def post(c: TestClient, data: bytes, headers=AUTH, **fields):
    form = {"model": "voxt", **fields}
    return c.post("/v1/audio/transcriptions", headers=headers, data=form,
                  files={"file": ("audio.wav", data, "audio/wav")})


def test_health_requires_token():
    c, _ = client()
    assert c.get("/health").status_code == 401
    assert c.get("/health", headers={"Authorization": "Bearer wrong"}).status_code == 401
    r = c.get("/health", headers=AUTH)
    assert r.status_code == 200
    assert r.json()["status"] == "ready"


def test_transcription_requires_token():
    c, engine = client()
    r = post(c, wav_bytes(1.0), headers={})
    assert r.status_code == 401
    assert r.json()["error"]["type"] == "unauthorized"
    assert engine.calls == []


def test_transcription_json():
    c, engine = client()
    r = post(c, wav_bytes(2.0), language="ko", transcript_mode="verbatim", headers={**AUTH, "X-Request-Id": "42"})
    assert r.status_code == 200, r.text
    body = r.json()
    assert body["text"] == "테스트 돌려줘"
    assert body["duration"] == 2.0
    assert body["language"] == "ko"
    assert body["transcript_mode"] == "verbatim"
    assert r.headers["x-request-id"] == "42"
    audio, language, mode = engine.calls[0]
    assert (language, mode) == ("ko", "verbatim")
    assert audio.dtype == np.float32 and audio.ndim == 1 and len(audio) == 2 * SAMPLE_RATE


def test_defaults_are_auto_and_clean():
    c, engine = client()
    assert post(c, wav_bytes(1.0)).status_code == 200
    _, language, mode = engine.calls[0]
    assert (language, mode) == ("auto", "clean")


def test_resamples_and_downmixes():
    c, engine = client()
    r = post(c, wav_bytes(1.5, sr=48_000, channels=2))
    assert r.status_code == 200
    audio, _, _ = engine.calls[0]
    assert audio.ndim == 1
    assert abs(len(audio) - int(1.5 * SAMPLE_RATE)) <= 2


def test_text_response_format():
    c, _ = client()
    r = post(c, wav_bytes(1.0), response_format="text")
    assert r.status_code == 200
    assert r.headers["content-type"].startswith("text/plain")
    assert r.text == "테스트 돌려줘"


@pytest.mark.parametrize("field,value", [("language", "xx"), ("transcript_mode", "fast"), ("response_format", "srt")])
def test_rejects_bad_options(field, value):
    c, engine = client()
    r = post(c, wav_bytes(1.0), **{field: value})
    assert r.status_code == 400
    assert engine.calls == []


def test_missing_file_is_400():
    c, _ = client()
    r = c.post("/v1/audio/transcriptions", headers=AUTH, data={"model": "voxt"})
    assert r.status_code == 400
    assert "file" in r.json()["error"]["message"]


def test_invalid_audio_is_400():
    c, engine = client()
    r = post(c, b"not a wav file at all")
    assert r.status_code == 400
    assert r.json()["error"]["type"] == "invalid_audio"
    assert engine.calls == []


def test_very_short_audio_skips_model():
    c, engine = client()
    r = post(c, wav_bytes(0.05))
    assert r.status_code == 200
    assert r.json()["text"] == ""
    assert engine.calls == []


def test_not_ready_is_503():
    c, _ = client(FakeEngine(status="loading"))
    r = post(c, wav_bytes(1.0))
    assert r.status_code == 503
    assert r.json()["error"]["type"] == "model_not_ready"


def test_body_too_large_is_rejected_before_parsing():
    c, engine = client(max_body=100_000)
    r = post(c, wav_bytes(5.0))  # 약 160KB
    assert r.status_code == 413
    assert engine.calls == []


def test_missing_content_length_is_411():
    c, _ = client()

    def chunks():
        yield b"--x\r\n"

    r = c.post("/v1/audio/transcriptions", headers={**AUTH, "Content-Type": "multipart/form-data; boundary=x"},
               content=chunks())
    assert r.status_code == 411


def test_upload_stays_in_memory(monkeypatch):
    """5분 길이(약 9.6MB) 업로드가 디스크 임시 파일로 넘어가지 않는다."""
    def no_rollover(self):
        raise AssertionError("업로드가 디스크로 넘어갔습니다")

    monkeypatch.setattr(tempfile.SpooledTemporaryFile, "rollover", no_rollover)
    c, engine = client()
    r = post(c, wav_bytes(300.0))
    assert r.status_code == 200, r.text
    assert len(engine.calls[0][0]) == 300 * SAMPLE_RATE
