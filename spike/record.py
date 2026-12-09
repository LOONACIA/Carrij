"""검증용 샘플 녹음 도구.

사용법 (voxt 폴더에서):
    uv run --project server --group spike python spike/record.py          # 목록 전체를 순서대로
    uv run --project server --group spike python spike/record.py --only mixed_auth long
    uv run --project server --group spike python spike/record.py --free my_prompt   # 자유 발화 (채점 기준 없음)
    uv run --project server --group spike python spike/record.py --list-devices

Enter로 녹음 시작, 다시 Enter로 종료. 16kHz mono WAV로 spike/samples/에 저장한다.
"""

from __future__ import annotations

import argparse
import json
import queue
import sys
from pathlib import Path

import numpy as np
import sounddevice as sd
import soundfile as sf

sys.path.insert(0, str(Path(__file__).resolve().parent))
from sentences import SENTENCES  # noqa: E402

SAMPLE_RATE = 16_000
SAMPLES_DIR = Path(__file__).resolve().parent / "samples"


def record_until_enter(device: int | None) -> np.ndarray:
    chunks: queue.Queue[np.ndarray] = queue.Queue()

    def callback(indata, frames, time_info, status):  # noqa: ARG001
        if status:
            print(f"  [경고] {status}", file=sys.stderr)
        chunks.put(indata.copy())

    input("  Enter를 누르면 녹음 시작 ▶ ")
    with sd.InputStream(samplerate=SAMPLE_RATE, channels=1, dtype="float32",
                        device=device, callback=callback):
        input("  🔴 녹음 중... 끝나면 Enter ")
    parts = []
    while not chunks.empty():
        parts.append(chunks.get())
    return np.concatenate(parts)[:, 0] if parts else np.zeros(0, dtype=np.float32)


def save(sample_id: str, audio: np.ndarray, meta: dict) -> None:
    SAMPLES_DIR.mkdir(parents=True, exist_ok=True)
    sf.write(SAMPLES_DIR / f"{sample_id}.wav", audio, SAMPLE_RATE, subtype="PCM_16")
    (SAMPLES_DIR / f"{sample_id}.json").write_text(
        json.dumps(meta, ensure_ascii=False, indent=2), encoding="utf-8")
    peak = float(np.max(np.abs(audio))) if audio.size else 0.0
    print(f"  저장: samples/{sample_id}.wav  ({audio.size / SAMPLE_RATE:.1f}초, 최대 음량 {peak:.2f})")
    if audio.size and peak < 0.05:
        print("  [경고] 소리가 매우 작습니다. 마이크 입력을 확인하세요.")


def record_item(item: dict, device: int | None) -> None:
    print()
    print(f"[{item['id']}] ({item['category']})")
    if item.get("note"):
        print(f"  ※ {item['note']}")
    if item["read"]:
        print(f"  읽을 문장: {item['read']}")
    while True:
        audio = record_until_enter(device)
        answer = input("  저장할까요? [Enter=저장 / r=다시 녹음 / s=건너뛰기] ").strip().lower()
        if answer == "r":
            continue
        if answer == "s":
            print("  건너뜀")
            return
        save(item["id"], audio, {
            "id": item["id"], "category": item["category"],
            "read": item["read"], "ref": item.get("ref", item["read"]),
            "must": item.get("must", []),
        })
        return


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--only", nargs="+", help="녹음할 문장 id")
    parser.add_argument("--free", metavar="NAME", help="자유 발화를 NAME으로 녹음 (채점 기준 없음)")
    parser.add_argument("--device", type=int, help="입력 장치 번호 (기본: Windows 기본 장치)")
    parser.add_argument("--list-devices", action="store_true")
    args = parser.parse_args()

    sys.stdout.reconfigure(encoding="utf-8")
    try:
        run(args)
    except EOFError:
        # Windows에서는 stdin이 NUL이어도 isatty()가 True라서, 실제로 읽어 봐야 알 수 있다
        sys.exit("\n키보드 입력을 받을 수 없는 환경입니다. 직접 연 터미널에서 실행하거나 창 버전을 쓰세요:\n"
                 "  uv run --project server --group spike python spike/record_gui.py")


def run(args: argparse.Namespace) -> None:
    if args.list_devices:
        print(sd.query_devices())
        return

    default_in = sd.query_devices(kind="input")
    print(f"입력 장치: {default_in['name'] if args.device is None else sd.query_devices(args.device)['name']}")

    if args.free:
        record_item({"id": args.free, "category": "free", "read": "", "ref": None,
                     "note": "자유롭게 말하세요."}, args.device)
        return

    items = SENTENCES
    if args.only:
        wanted = set(args.only)
        items = [s for s in SENTENCES if s["id"] in wanted]
        missing = wanted - {s["id"] for s in items}
        if missing:
            sys.exit(f"없는 id: {', '.join(sorted(missing))}")

    print(f"{len(items)}개 문장을 녹음합니다. 평소 프롬프트를 말하듯 자연스럽게 읽어주세요.")
    for item in items:
        record_item(item, args.device)
    print("\n완료. 다음: uv run --project server python spike/transcribe_matrix.py")


if __name__ == "__main__":
    main()
