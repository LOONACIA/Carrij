"""업로드된 오디오 바이트를 16kHz mono float32 배열로 바꾼다. 디스크를 쓰지 않는다."""

from __future__ import annotations

import io

import numpy as np
import soundfile as sf
import soxr

from . import SAMPLE_RATE


class AudioDecodeError(ValueError):
    pass


def decode_audio(data: bytes) -> np.ndarray:
    """WAV/FLAC/OGG 등 libsndfile이 읽는 형식을 받는다. 다채널은 평균으로 mono를 만든다."""
    if not data:
        raise AudioDecodeError("오디오가 비어 있습니다.")
    try:
        audio, sr = sf.read(io.BytesIO(data), dtype="float32", always_2d=True)
    except Exception as e:  # soundfile은 형식별로 여러 예외를 던진다
        raise AudioDecodeError(f"오디오를 읽을 수 없습니다: {e}") from e
    audio = audio.mean(axis=1)
    if sr != SAMPLE_RATE:
        audio = soxr.resample(audio, sr, SAMPLE_RATE)
    return np.ascontiguousarray(audio, dtype=np.float32)
