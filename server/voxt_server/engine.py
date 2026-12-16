"""Cohere Transcribe 모델 로딩과 추론. 로딩은 백그라운드 스레드, 추론은 한 번에 한 건."""

from __future__ import annotations

import logging
import threading
import time
from dataclasses import dataclass

import numpy as np

from . import SAMPLE_RATE

log = logging.getLogger("voxt.engine")


@dataclass
class Transcription:
    text: str
    processing_s: float


def resolve_device(requested: str, torch) -> str:
    """auto면 CUDA → MPS(Apple Silicon) → CPU 순으로 고른다. 지정한 장치를 쓸 수 없으면 오류."""
    cuda = torch.cuda.is_available()
    mps_backend = getattr(torch.backends, "mps", None)
    mps = mps_backend is not None and mps_backend.is_available()
    if requested == "auto":
        return "cuda" if cuda else "mps" if mps else "cpu"
    if requested == "cuda" and not cuda:
        raise RuntimeError("CUDA를 사용할 수 없습니다 (--device cuda).")
    if requested == "mps" and not mps:
        raise RuntimeError("MPS를 사용할 수 없습니다 (--device mps). Apple Silicon Mac과 macOS 14 이상이 필요합니다.")
    return requested


class AsrEngine:
    """status: loading → ready | error. transcribe()는 ready일 때만 부른다."""

    def __init__(self, model_id: str, device: str = "auto", dtype: str = "auto", threads: int | None = None):
        self.model_id = model_id
        self.requested_device = device
        self.requested_dtype = dtype
        self.threads = threads
        self.status = "loading"
        self.error: str | None = None
        self.device: str | None = None
        self.dtype: str | None = None
        self.load_s: float | None = None
        self._lock = threading.Lock()
        self._model = None
        self._processor = None
        self._torch = None

    def start_loading(self) -> None:
        threading.Thread(target=self._load, name="model-loader", daemon=True).start()

    def _load(self) -> None:
        t0 = time.perf_counter()
        try:
            import torch
            from huggingface_hub import snapshot_download
            from transformers import AutoModelForSpeechSeq2Seq, AutoProcessor
            from transformers.utils import logging as hf_logging

            hf_logging.disable_progress_bar()  # 로그 파일에 진행 막대가 쌓이지 않게
            if self.threads:
                torch.set_num_threads(self.threads)
            device = resolve_device(self.requested_device, torch)
            dtype = "auto" if self.requested_dtype == "auto" else getattr(torch, self.requested_dtype)

            try:  # 캐시에 있으면 네트워크 확인 없이 바로 쓴다
                path = snapshot_download(self.model_id, local_files_only=True)
            except Exception:
                log.info("모델 파일을 내려받습니다: %s", self.model_id)
                path = snapshot_download(self.model_id)

            processor = AutoProcessor.from_pretrained(path)
            # use_kernels=False: transformers가 기본으로 받아 쓰는 Hub 커널(liger)은 triton이 필요해 Windows에서 실패한다
            model = AutoModelForSpeechSeq2Seq.from_pretrained(path, device_map=device, dtype=dtype, use_kernels=False)
            model.eval()
            self._torch, self._processor, self._model = torch, processor, model
            self.device, self.dtype = str(model.device), str(model.dtype).removeprefix("torch.")

            # 첫 추론은 느리므로 무음 1초로 미리 한 번 돌린다
            self._run(np.zeros(SAMPLE_RATE, dtype=np.float32), "ko", "clean")
            self.load_s = time.perf_counter() - t0
            self.status = "ready"
            log.info("모델 준비 완료: %s (%s, %s) %.1f초", self.model_id, self.device, self.dtype, self.load_s)
        except Exception as e:
            self.error = f"{type(e).__name__}: {e}"
            self.status = "error"
            log.exception("모델 로딩 실패")

    def transcribe(self, audio: np.ndarray, language: str, mode: str) -> Transcription:
        if self.status != "ready":
            raise RuntimeError(f"모델이 준비되지 않았습니다 ({self.status}).")
        with self._lock:
            t0 = time.perf_counter()
            text = self._run(audio, language, mode)
            return Transcription(text=text, processing_s=time.perf_counter() - t0)

    def _run(self, audio: np.ndarray, language: str, mode: str) -> str:
        torch, processor, model = self._torch, self._processor, self._model
        inputs = processor.apply_transcription_request(
            audio, language=None if language == "auto" else language, transcript_mode=mode)
        inputs = inputs.to(model.device, dtype=model.dtype)
        with torch.inference_mode():
            outputs = model.generate(**inputs)
        decode_kwargs = {"skip_special_tokens": True}
        if "audio_chunk_index" in inputs:
            decode_kwargs["audio_chunk_index"] = inputs["audio_chunk_index"]
        return processor.decode(outputs, **decode_kwargs)[0].strip()

    def health(self) -> dict:
        return {"status": self.status, "model": self.model_id, "device": self.device, "dtype": self.dtype,
                "load_s": None if self.load_s is None else round(self.load_s, 1), "error": self.error}


FAKE_MODEL = "fake"


class FakeAsrEngine:
    """`--model fake`: 모델 없이 곧바로 뜨는 가짜 엔진 (확인용 하네스, AGENTS.md).

    torch·transformers를 불러오지 않고 잠깐(`load_s`) 로딩한 척한 뒤, 받은 오디오의 길이·언어·방식을 적은 문장을 돌려준다.
    앱과 서버의 HTTP 흐름(페어링, 인증, 받아쓰기, 붙여넣기)을 실제 모델 없이 몇 초 만에 돌려 보기 위한 것.
    """

    def __init__(self, load_s: float = 1.0):
        self.model_id = FAKE_MODEL
        self.status = "loading"
        self.error: str | None = None
        self._load_s = load_s

    def start_loading(self) -> None:
        threading.Timer(self._load_s, self._ready).start()

    def _ready(self) -> None:
        self.status = "ready"
        log.info("가짜 모델 준비 (--model fake)")

    def transcribe(self, audio: np.ndarray, language: str, mode: str) -> Transcription:
        if self.status != "ready":
            raise RuntimeError(f"모델이 준비되지 않았습니다 ({self.status}).")
        seconds = len(audio) / SAMPLE_RATE
        return Transcription(text=f"가짜 받아쓰기 {seconds:.1f}초 ({language}, {mode})", processing_s=0.0)

    def health(self) -> dict:
        return {"status": self.status, "model": self.model_id, "device": "cpu", "dtype": None,
                "load_s": self._load_s if self.status == "ready" else None, "error": None}
