"""녹음 샘플을 언어(auto/ko) × 전사 모드(clean/verbatim) 조합으로 인식하고 비교 보고서를 만든다.

사용법 (voxt 폴더에서):
    uv run --project server python spike/transcribe_matrix.py                      # 2.0, GPU
    uv run --project server python spike/transcribe_matrix.py --model nano --device cpu
    uv run --project server python spike/transcribe_matrix.py --model nano --device cpu --threads 4 --dtype float32
    uv run --project server python spike/transcribe_matrix.py --device mps --dtype float16   # Apple Silicon Mac

결과: spike/results/<모델>-<장치>-<dtype>-<시각>.md (+ .json)
"""

from __future__ import annotations

import argparse
import json
import os
import platform
import subprocess
import re
import sys
import time
import unicodedata
from dataclasses import asdict, dataclass, field
from datetime import datetime
from pathlib import Path

import numpy as np
import soundfile as sf
import soxr

# MPS가 지원하지 않는 연산은 CPU로 처리 (torch import 전에 설정해야 한다). 서버와 같은 조건으로 잰다
os.environ.setdefault("PYTORCH_ENABLE_MPS_FALLBACK", "1")

SPIKE_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(SPIKE_DIR))
from sentences import SENTENCES  # noqa: E402

MODEL_IDS = {
    "2.0": "CohereLabs/cohere-transcribe-2.0",
    "nano": "CohereLabs/cohere-transcribe-2.0-nano",
}
SAMPLE_RATE = 16_000
FILLERS = {"음", "어", "그", "아", "으음", "어어", "음음", "uh", "um"}
ASCII_TERM = re.compile(r"[A-Za-z][A-Za-z0-9_+\-]*(?:\.[A-Za-z0-9_+\-]+)*")


# ---------------------------------------------------------------- 지표

def normalize_for_cer(text: str) -> str:
    """문자와 숫자만 남기고 소문자로. 공백과 문장부호는 무시한다."""
    text = unicodedata.normalize("NFC", text).lower()
    return "".join(ch for ch in text if unicodedata.category(ch)[0] in "LN")


def levenshtein(a: str, b: str) -> int:
    if len(a) < len(b):
        a, b = b, a
    prev = list(range(len(b) + 1))
    for i, ca in enumerate(a, 1):
        cur = [i]
        for j, cb in enumerate(b, 1):
            cur.append(min(prev[j] + 1, cur[j - 1] + 1, prev[j - 1] + (ca != cb)))
        prev = cur
    return prev[-1]


def cer(ref: str, hyp: str) -> float | None:
    r, h = normalize_for_cer(ref), normalize_for_cer(hyp)
    if not r:
        return None
    return levenshtein(r, h) / len(r)


def english_terms(ref: str) -> list[str]:
    return [m.group(0) for m in ASCII_TERM.finditer(ref)]


def term_hits(ref: str, hyp: str) -> tuple[int, int, list[str]]:
    """기준 문장의 영어 용어가 결과에 알파벳 그대로 들어 있는지 (대소문자 무시)."""
    terms = english_terms(ref)
    hyp_l = hyp.lower()
    missed = [t for t in terms if t.lower() not in hyp_l]
    return len(terms) - len(missed), len(terms), missed


def must_hits(must: list[str], hyp: str) -> tuple[int, int, list[str]]:
    hyp_ns = re.sub(r"\s+", "", hyp)
    missed = [m for m in must if re.sub(r"\s+", "", m) not in hyp_ns]
    return len(must) - len(missed), len(must), missed


def filler_count(hyp: str) -> int:
    words = re.findall(r"[\w']+", hyp.lower())
    return sum(w in FILLERS for w in words)


# ---------------------------------------------------------------- 데이터

@dataclass
class Sample:
    id: str
    category: str
    ref: str | None
    must: list[str]
    audio: np.ndarray
    duration: float


@dataclass
class Run:
    sample_id: str
    language: str
    mode: str
    text: str
    total_s: float
    generate_s: float
    cer: float | None = None
    terms_hit: int = 0
    terms_total: int = 0
    terms_missed: list[str] = field(default_factory=list)
    must_hit: int = 0
    must_total: int = 0
    must_missed: list[str] = field(default_factory=list)
    fillers: int = 0


def load_audio(path: Path) -> np.ndarray:
    audio, sr = sf.read(path, dtype="float32", always_2d=True)
    audio = audio.mean(axis=1)
    if sr != SAMPLE_RATE:
        audio = soxr.resample(audio, sr, SAMPLE_RATE).astype(np.float32)
    return audio


def load_samples(samples_dir: Path, only: list[str] | None) -> list[Sample]:
    by_id = {s["id"]: s for s in SENTENCES}
    order = {s["id"]: i for i, s in enumerate(SENTENCES)}
    samples = []
    for wav in sorted(samples_dir.glob("*.wav")):
        sid = wav.stem
        if only and sid not in only:
            continue
        meta_path = wav.with_suffix(".json")
        if meta_path.exists():
            meta = json.loads(meta_path.read_text(encoding="utf-8"))
        else:
            s = by_id.get(sid, {})
            meta = {"category": s.get("category", "free"), "ref": s.get("ref", s.get("read")),
                    "must": s.get("must", [])}
        audio = load_audio(wav)
        samples.append(Sample(id=sid, category=meta.get("category", "free"), ref=meta.get("ref"),
                              must=meta.get("must") or [], audio=audio,
                              duration=audio.size / SAMPLE_RATE))
    samples.sort(key=lambda s: (order.get(s.id, len(order)), s.id))
    return samples


# ---------------------------------------------------------------- 실행

def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--model", choices=MODEL_IDS, default="2.0")
    parser.add_argument("--device", choices=["auto", "cuda", "mps", "cpu"], default="auto")
    parser.add_argument("--dtype", choices=["auto", "bfloat16", "float16", "float32"], default="auto",
                        help="auto는 모델 기본값(BF16)")
    parser.add_argument("--threads", type=int, help="CPU 스레드 수 (노트북 흉내용)")
    parser.add_argument("--samples", type=Path, default=SPIKE_DIR / "samples")
    parser.add_argument("--only", nargs="+", help="이 id의 샘플만")
    parser.add_argument("--langs", nargs="+", default=["auto", "ko"])
    parser.add_argument("--modes", nargs="+", default=["clean", "verbatim"])
    parser.add_argument("--out", type=Path, default=SPIKE_DIR / "results")
    args = parser.parse_args()
    sys.stdout.reconfigure(encoding="utf-8")

    samples = load_samples(args.samples, args.only)
    if not samples:
        sys.exit(f"샘플이 없습니다: {args.samples} (spike/record.py로 녹음하세요)")
    print(f"샘플 {len(samples)}개, 조합 {len(args.langs) * len(args.modes)}개")

    timings: dict[str, float] = {}
    t = time.perf_counter()
    import torch
    import transformers
    from huggingface_hub import snapshot_download
    from transformers import AutoModelForSpeechSeq2Seq, AutoProcessor
    timings["import_s"] = time.perf_counter() - t

    if args.threads:
        torch.set_num_threads(args.threads)
    device = args.device
    mps_ok = torch.backends.mps.is_available()
    if device == "auto":
        device = "cuda" if torch.cuda.is_available() else "mps" if mps_ok else "cpu"
    if device == "cuda" and not torch.cuda.is_available():
        sys.exit("CUDA를 사용할 수 없습니다.")
    if device == "mps" and not mps_ok:
        sys.exit("MPS를 사용할 수 없습니다 (Apple Silicon Mac, macOS 14 이상 필요).")
    dtype = "auto" if args.dtype == "auto" else getattr(torch, args.dtype)
    model_id = MODEL_IDS[args.model]

    def sync() -> None:
        if device == "cuda":
            torch.cuda.synchronize()
        elif device == "mps":
            torch.mps.synchronize()

    t = time.perf_counter()
    snapshot_download(model_id)
    timings["download_or_cache_check_s"] = time.perf_counter() - t
    print(f"모델 파일 준비: {timings['download_or_cache_check_s']:.1f}초")

    t = time.perf_counter()
    processor = AutoProcessor.from_pretrained(model_id)
    # use_kernels=False: transformers가 기본으로 받아 쓰는 Hub 커널(liger)은 triton이 필요해 Windows에서 실패한다
    model = AutoModelForSpeechSeq2Seq.from_pretrained(model_id, device_map=device, dtype=dtype, use_kernels=False)
    model.eval()
    sync()
    timings["model_load_s"] = time.perf_counter() - t
    print(f"모델 로딩: {timings['model_load_s']:.1f}초 ({model.device}, {model.dtype})")

    def transcribe(audio: np.ndarray, language: str, mode: str) -> tuple[str, float, float]:
        sync()
        t0 = time.perf_counter()
        inputs = processor.apply_transcription_request(
            audio, language=None if language == "auto" else language, transcript_mode=mode)
        inputs = inputs.to(model.device, dtype=model.dtype)
        sync()
        t1 = time.perf_counter()
        with torch.inference_mode():
            outputs = model.generate(**inputs)
        sync()
        t2 = time.perf_counter()
        decode_kwargs = {"skip_special_tokens": True}
        if "audio_chunk_index" in inputs:
            decode_kwargs["audio_chunk_index"] = inputs["audio_chunk_index"]
        text = processor.decode(outputs, **decode_kwargs)[0]
        t3 = time.perf_counter()
        return text.strip(), t3 - t0, t2 - t1

    if device == "cuda":
        torch.cuda.reset_peak_memory_stats()

    # 첫 추론 (워밍업): 측정해서 따로 기록
    first = samples[0]
    _, first_total, _ = transcribe(first.audio, args.langs[0], args.modes[0])
    timings["first_inference_s"] = first_total
    timings["first_inference_clip_s"] = first.duration
    print(f"첫 추론: {first_total:.2f}초 ({first.id}, {first.duration:.1f}초 클립)")

    runs: list[Run] = []
    for s in samples:
        print(f"\n[{s.id}] {s.duration:.1f}초")
        for lang in args.langs:
            for mode in args.modes:
                text, total_s, gen_s = transcribe(s.audio, lang, mode)
                run = Run(sample_id=s.id, language=lang, mode=mode, text=text,
                          total_s=total_s, generate_s=gen_s, fillers=filler_count(text))
                if s.ref:
                    run.cer = cer(s.ref, text)
                    run.terms_hit, run.terms_total, run.terms_missed = term_hits(s.ref, text)
                if s.must:
                    run.must_hit, run.must_total, run.must_missed = must_hits(s.must, text)
                runs.append(run)
                cer_txt = f"CER {run.cer:.1%}" if run.cer is not None else ""
                print(f"  {lang:>4} {mode:<8} {total_s:5.2f}s {cer_txt:>10}  {text}")

    if device == "cuda":
        timings["peak_vram_gb"] = torch.cuda.max_memory_allocated() / 1024**3
    elif device == "mps":  # MPS는 최대치 기록이 없어 끝난 시점에 드라이버가 잡고 있는 양을 적는다
        timings["mps_driver_gb"] = torch.mps.driver_allocated_memory() / 1024**3

    env = {
        "model": model_id, "device": device, "dtype": str(model.dtype),
        "threads": torch.get_num_threads(),
        "torch": torch.__version__, "transformers": transformers.__version__,
        "gpu": torch.cuda.get_device_name(0) if device == "cuda" else mac_chip() if device == "mps" else None,
    }
    write_report(args, env, timings, samples, runs)


def mac_chip() -> str:
    try:
        return subprocess.run(["sysctl", "-n", "machdep.cpu.brand_string"], capture_output=True, text=True,
                              check=True).stdout.strip()
    except Exception:
        return platform.machine()


# ---------------------------------------------------------------- 보고서

def fmt_pct(v: float | None) -> str:
    return "-" if v is None else f"{v:.1%}"


def write_report(args, env: dict, timings: dict, samples: list[Sample], runs: list[Run]) -> None:
    args.out.mkdir(parents=True, exist_ok=True)
    stamp = datetime.now().strftime("%Y%m%d-%H%M%S")
    dtype_name = env["dtype"].replace("torch.", "")
    name = f"{args.model}-{env['device']}-{dtype_name}-{stamp}"
    md_path, json_path = args.out / f"{name}.md", args.out / f"{name}.json"  # "2.0"의 ".0"이 확장자로 잘리지 않게
    by_id = {s.id: s for s in samples}

    hw = env["gpu"] or f"{env['threads']} threads"
    lines = [f"# 인식 비교: {env['model']}", ""]
    lines += [f"- 장치: {env['device']} ({hw}), dtype {dtype_name}",
              f"- torch {env['torch']}, transformers {env['transformers']}", ""]
    lines += ["## 시간", "",
              "| 항목 | 값 |", "|---|---|",
              f"| import | {timings['import_s']:.1f}초 |",
              f"| 모델 파일 준비(다운로드 또는 캐시 확인) | {timings['download_or_cache_check_s']:.1f}초 |",
              f"| 모델 로딩 | {timings['model_load_s']:.1f}초 |",
              f"| 첫 추론 ({timings['first_inference_clip_s']:.1f}초 클립) | {timings['first_inference_s']:.2f}초 |"]
    if "peak_vram_gb" in timings:
        lines.append(f"| 최대 VRAM | {timings['peak_vram_gb']:.2f} GB |")
    if "mps_driver_gb" in timings:
        lines.append(f"| MPS 메모리(끝난 시점) | {timings['mps_driver_gb']:.2f} GB |")
    lines.append("")

    lines += ["## 조합별 요약", "",
              "- CER: 공백·문장부호를 뺀 글자 오류율 (낮을수록 좋음). 무음·자유 발화 제외",
              "- 영어 용어: 기준 문장의 영어 단어가 알파벳 그대로 나온 비율",
              "- 필수 표현: 부정어·숫자 등 빠지면 안 되는 표현이 남은 비율",
              "- 지연: 전처리+추론+디코딩. RTF = 지연 ÷ 클립 길이", "",
              "| 언어 | 모드 | 평균 CER | 영어 용어 | 필수 표현 | 무음 출력 | 군더더기(filler 샘플) | 평균 지연 | 평균 RTF |",
              "|---|---|---|---|---|---|---|---|---|"]
    for lang in args.langs:
        for mode in args.modes:
            rs = [r for r in runs if r.language == lang and r.mode == mode]
            cers = [r.cer for r in rs if r.cer is not None]
            th, tt = sum(r.terms_hit for r in rs), sum(r.terms_total for r in rs)
            mh, mt = sum(r.must_hit for r in rs), sum(r.must_total for r in rs)
            silence = [r for r in rs if by_id[r.sample_id].category == "silence"]
            filler = [r for r in rs if by_id[r.sample_id].category == "filler"]
            lat = [r.total_s for r in rs]
            rtf = [r.total_s / by_id[r.sample_id].duration for r in rs if by_id[r.sample_id].duration > 0]
            lines.append(
                f"| {lang} | {mode} | {fmt_pct(sum(cers) / len(cers) if cers else None)} "
                f"| {f'{th}/{tt}' if tt else '-'} | {f'{mh}/{mt}' if mt else '-'} "
                f"| {', '.join(f'{len(r.text)}자' for r in silence) or '-'} "
                f"| {', '.join(str(r.fillers) for r in filler) or '-'} "
                f"| {sum(lat) / len(lat):.2f}초 | {sum(rtf) / len(rtf):.3f} |")
    lines.append("")

    lines += ["## 샘플별 결과", ""]
    for s in samples:
        lines += [f"### {s.id} ({s.category}, {s.duration:.1f}초)", ""]
        if s.ref is not None:
            lines += [f"기준: {s.ref or '(무음)'}", ""]
        lines += ["| 언어 | 모드 | 결과 | CER | 놓친 영어 용어 | 놓친 필수 표현 | 지연 |",
                  "|---|---|---|---|---|---|---|"]
        for r in (r for r in runs if r.sample_id == s.id):
            text = r.text.replace("|", "\\|") or "(빈 결과)"
            lines.append(f"| {r.language} | {r.mode} | {text} | {fmt_pct(r.cer)} "
                         f"| {', '.join(r.terms_missed) or '-'} | {', '.join(r.must_missed) or '-'} "
                         f"| {r.total_s:.2f}초 |")
        lines.append("")

    md_path.write_text("\n".join(lines), encoding="utf-8")
    json_path.write_text(json.dumps({
        "env": env, "timings": timings,
        "samples": [{"id": s.id, "category": s.category, "ref": s.ref, "duration": s.duration} for s in samples],
        "runs": [asdict(r) for r in runs],
    }, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"\n보고서: {md_path}")


if __name__ == "__main__":
    main()
