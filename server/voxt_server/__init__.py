"""voxt 추론 서버: Cohere Transcribe 모델로 음성을 텍스트로 바꾸는 OpenAI 호환 HTTP 서버."""

__version__ = "0.1.0"

SAMPLE_RATE = 16_000

MODEL_ALIASES = {
    "2.0": "CohereLabs/cohere-transcribe-2.0",
    "nano": "CohereLabs/cohere-transcribe-2.0-nano",
}

# 모델 카드 기준 지원 언어 (ISO 639-1)
LANGUAGES = {"ar", "de", "el", "en", "es", "fr", "it", "ja", "ko", "nl", "pl", "pt", "vi", "zh"}
TRANSCRIPT_MODES = {"clean", "verbatim"}


def resolve_model_id(name: str) -> str:
    return MODEL_ALIASES.get(name, name)
