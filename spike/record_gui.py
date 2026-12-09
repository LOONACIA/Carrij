"""검증용 샘플 녹음 도구 (창 버전). 터미널 입력이 없는 환경(Claude Code의 ! 명령 등)에서도 동작한다.

사용법 (voxt 폴더에서):
    uv run --project server --group spike python spike/record_gui.py
    uv run --project server --group spike python spike/record_gui.py --only mixed_auth long
    uv run --project server --group spike python spike/record_gui.py --free my_prompt

조작: Space = 녹음 시작/종료, Enter = 다음 문장, R = 다시 녹음, S = 건너뛰기, Esc = 녹음 취소
"""

from __future__ import annotations

import argparse
import sys
import threading
import tkinter as tk
from pathlib import Path
from tkinter import font as tkfont

import numpy as np
import sounddevice as sd

sys.stdout.reconfigure(encoding="utf-8")
sys.path.insert(0, str(Path(__file__).resolve().parent))
from record import SAMPLE_RATE, SAMPLES_DIR, save  # noqa: E402
from sentences import SENTENCES  # noqa: E402

IDLE, RECORDING, SAVED, DONE = "idle", "recording", "saved", "done"


class Recorder:
    def __init__(self, device: int | None) -> None:
        self.device = device
        self.chunks: list[np.ndarray] = []
        self.level = 0.0
        self.lock = threading.Lock()
        self.stream: sd.InputStream | None = None

    def _callback(self, indata, frames, time_info, status) -> None:  # noqa: ARG002
        with self.lock:
            self.chunks.append(indata[:, 0].copy())
        self.level = float(np.sqrt(np.mean(indata[:, 0] ** 2)))

    def start(self) -> None:
        self.chunks = []
        self.stream = sd.InputStream(samplerate=SAMPLE_RATE, channels=1, dtype="float32",
                                     device=self.device, callback=self._callback)
        self.stream.start()

    def stop(self) -> np.ndarray:
        if self.stream is not None:
            self.stream.stop()
            self.stream.close()
            self.stream = None
        self.level = 0.0
        with self.lock:
            return np.concatenate(self.chunks) if self.chunks else np.zeros(0, dtype=np.float32)

    def elapsed(self) -> float:
        with self.lock:
            return sum(c.size for c in self.chunks) / SAMPLE_RATE


class App:
    def __init__(self, root: tk.Tk, items: list[dict], recorder: Recorder) -> None:
        self.root, self.items, self.rec = root, items, recorder
        self.index, self.state = 0, IDLE
        self.saved_count = 0

        root.title("voxt 검증 녹음")
        root.geometry("900x470")
        root.configure(padx=24, pady=20)
        big = tkfont.Font(size=20)
        mid = tkfont.Font(size=12)

        self.progress = tk.Label(root, font=mid, anchor="w")
        self.progress.pack(fill="x")
        self.note = tk.Label(root, font=mid, fg="#b05a00", anchor="w", justify="left", wraplength=840)
        self.note.pack(fill="x", pady=(4, 0))
        self.sentence = tk.Label(root, font=big, anchor="w", justify="left", wraplength=840)
        self.sentence.pack(fill="both", expand=True, pady=12)
        self.meter = tk.Canvas(root, height=14, bg="#e6e6e6", highlightthickness=0)
        self.meter.pack(fill="x")
        self.status = tk.Label(root, font=mid, anchor="w", justify="left")
        self.status.pack(fill="x", pady=(10, 0))
        self.help = tk.Label(root, font=mid, fg="#666", anchor="w",
                             text="Space 녹음 시작/종료 · Enter 다음 · R 다시 녹음 · S 건너뛰기 · Esc 녹음 취소")
        self.help.pack(fill="x", pady=(6, 0))
        # 한글 입력 상태에서는 R/S 키가 자모로 바뀌므로 버튼도 둔다. takefocus=0: Space가 버튼을 누르지 않게
        buttons = tk.Frame(root)
        buttons.pack(fill="x", pady=(10, 0))
        for label, action in (("녹음 시작/종료", self.toggle), ("다음", self.next),
                              ("다시 녹음", self.retry), ("건너뛰기", self.skip)):
            tk.Button(buttons, text=label, font=mid, takefocus=0, command=action).pack(side="left", padx=(0, 8))

        root.bind("<space>", lambda e: self.toggle())
        root.bind("<Return>", lambda e: self.next())
        root.bind("<Key-r>", lambda e: self.retry())
        root.bind("<Key-s>", lambda e: self.skip())
        root.bind("<Escape>", lambda e: self.cancel())
        root.protocol("WM_DELETE_WINDOW", self.close)
        self.show()
        self.tick()

    # ---------------------------------------------------------- 화면

    def show(self) -> None:
        if self.index >= len(self.items):
            self.state = DONE
            self.progress.config(text=f"완료: {self.saved_count}개 저장")
            self.note.config(text="")
            self.sentence.config(text="녹음이 끝났습니다. 창을 닫아주세요.", fg="black")
            self.status.config(text=f"저장 위치: {SAMPLES_DIR}")
            return
        item = self.items[self.index]
        self.progress.config(text=f"{self.index + 1} / {len(self.items)}   [{item['id']}] {item['category']}")
        self.note.config(text=f"※ {item['note']}" if item.get("note") else "")
        placeholder = "(자유롭게 말하세요)" if item["category"] == "free" else "(아무 말도 하지 마세요)"
        self.sentence.config(text=item["read"] or placeholder, fg="black")
        exists = (SAMPLES_DIR / f"{item['id']}.wav").exists()
        self.status.config(text="Space를 누르고 읽어주세요." + ("  (이미 녹음된 파일이 있음, 다시 녹음하면 덮어씀)" if exists else ""))

    def tick(self) -> None:
        self.meter.delete("all")
        if self.state == RECORDING:
            width = self.meter.winfo_width()
            level = min(1.0, self.rec.level * 8)
            self.meter.create_rectangle(0, 0, int(width * level), 14, fill="#d93025", width=0)
            self.status.config(text=f"🔴 녹음 중 {self.rec.elapsed():.1f}초  (Space로 종료)")
        self.root.after(50, self.tick)

    # ---------------------------------------------------------- 동작

    def toggle(self) -> None:
        if self.state in (IDLE, SAVED):
            self.rec.start()
            self.state = RECORDING
            self.sentence.config(fg="#1a73e8")
        elif self.state == RECORDING:
            audio = self.rec.stop()
            item = self.items[self.index]
            save(item["id"], audio, {
                "id": item["id"], "category": item["category"], "read": item["read"],
                "ref": item.get("ref", item["read"]), "must": item.get("must", []),
            })
            self.saved_count += 1
            self.state = SAVED
            self.sentence.config(fg="black")
            peak = float(np.max(np.abs(audio))) if audio.size else 0.0
            warn = "  ⚠ 소리가 매우 작습니다. 마이크를 확인하세요." if peak < 0.05 else ""
            self.status.config(text=f"✅ 저장됨 ({audio.size / SAMPLE_RATE:.1f}초). Enter = 다음, R = 다시 녹음{warn}")

    def next(self) -> None:
        if self.state == SAVED:
            self.index += 1
            self.state = IDLE
            self.show()

    def retry(self) -> None:
        if self.state == SAVED:
            self.state = IDLE
            self.toggle()

    def skip(self) -> None:
        if self.state in (IDLE, SAVED):
            self.index += 1
            self.state = IDLE
            self.show()

    def cancel(self) -> None:
        if self.state == RECORDING:
            self.rec.stop()
            self.state = IDLE
            self.sentence.config(fg="black")
            self.status.config(text="녹음을 취소했습니다. Space로 다시 시작하세요.")

    def close(self) -> None:
        if self.state == RECORDING:
            self.rec.stop()
        self.root.destroy()


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--only", nargs="+", help="녹음할 문장 id")
    parser.add_argument("--free", metavar="NAME", help="자유 발화를 NAME으로 녹음 (채점 기준 없음)")
    parser.add_argument("--device", type=int, help="입력 장치 번호 (기본: Windows 기본 장치)")
    args = parser.parse_args()

    if args.free:
        items = [{"id": args.free, "category": "free", "read": "", "ref": None,
                  "note": "평소 프롬프트를 말하듯 자유롭게 말하세요."}]
    elif args.only:
        wanted = set(args.only)
        items = [s for s in SENTENCES if s["id"] in wanted]
        missing = wanted - {s["id"] for s in items}
        if missing:
            sys.exit(f"없는 id: {', '.join(sorted(missing))}")
    else:
        items = SENTENCES

    name = sd.query_devices(args.device if args.device is not None else sd.default.device[0])["name"]
    print(f"입력 장치: {name}")
    root = tk.Tk()
    App(root, items, Recorder(args.device))
    root.lift()
    root.attributes("-topmost", True)
    root.after(500, lambda: root.attributes("-topmost", False))
    root.focus_force()
    root.mainloop()
    print("녹음 창을 닫았습니다.")


if __name__ == "__main__":
    main()
