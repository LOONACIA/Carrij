"""transcribe_matrix.py 결과(.json) 여러 개를 나란히 비교한다. 첫 파일이 기준.

사용법 (voxt 폴더에서):
    python spike/compare_results.py spike/results/2.0-cuda-*.json spike/results/2.0-mps-*.json spike/results/2.0-cpu-*.json

결과: 표준 출력 + spike/results/compare-<시각>.md
- 요약: 장치·dtype별 로딩, 정확도(CER·영어 용어·필수 표현), 지연(짧은 클립 평균, 가장 긴 클립)
- 기준과 다른 결과: 같은 샘플·언어·모드에서 글자가 달라진 것만
"""

from __future__ import annotations

import json
import sys
from datetime import datetime
from pathlib import Path

SHORT_CLIP_MAX_S = 10  # 평소 프롬프트 길이


def load(path: Path) -> dict:
    data = json.loads(path.read_text(encoding="utf-8"))
    data["path"] = path
    data["durations"] = {s["id"]: s["duration"] for s in data["samples"]}
    data["by_key"] = {(r["sample_id"], r["language"], r["mode"]): r for r in data["runs"]}
    return data


def label(d: dict) -> str:
    env = d["env"]
    return f"{env['device']} {env['dtype'].replace('torch.', '')}"


def pct(v: float | None) -> str:
    return "-" if v is None else f"{v:.1%}"


def summary_row(d: dict, keys: set) -> str:
    runs = [r for k, r in d["by_key"].items() if k in keys]
    dur, t = d["durations"], d["timings"]
    cers = [r["cer"] for r in runs if r["cer"] is not None]
    th, tt = sum(r["terms_hit"] for r in runs), sum(r["terms_total"] for r in runs)
    mh, mt = sum(r["must_hit"] for r in runs), sum(r["must_total"] for r in runs)
    short = [r["total_s"] for r in runs if 0 < dur[r["sample_id"]] <= SHORT_CLIP_MAX_S]
    longest = max({r["sample_id"] for r in runs}, key=dur.get)
    long_runs = [r["total_s"] for r in runs if r["sample_id"] == longest]
    mem = t.get("peak_vram_gb") or t.get("mps_driver_gb")
    return (f"| {label(d)} | {d['env'].get('gpu') or '-'} | {t['model_load_s']:.1f}초 "
            f"| {pct(sum(cers) / len(cers) if cers else None)} | {th}/{tt} | {mh}/{mt} "
            f"| {sum(short) / len(short):.2f}초 | {min(long_runs):.1f}~{max(long_runs):.1f}초 ({dur[longest]:.0f}초 클립) "
            f"| {f'{mem:.1f}GB' if mem else '-'} |")


def main() -> None:
    paths = [Path(p) for p in sys.argv[1:]]
    if len(paths) < 2:
        sys.exit(__doc__)
    results = [load(p) for p in paths]
    base = results[0]
    # 파일마다 돌린 언어·모드 조합이 다를 수 있어서, 모든 파일에 있는 (샘플, 언어, 모드)만 비교한다
    keys = set.intersection(*(set(d["by_key"]) for d in results))
    if not keys:
        sys.exit("모든 파일에 공통으로 있는 샘플·언어·모드 조합이 없습니다.")
    combos = sorted({(lang, mode) for _, lang, mode in keys})

    lines = ["# 장치별 인식 비교", "", f"기준: `{base['path'].name}` ({label(base)})",
             f"비교 범위: 모든 파일에 있는 {len(keys)}건 (언어·모드: {', '.join(f'{l}/{m}' for l, m in combos)})", ""]
    lines += ["| 장치·dtype | 칩 | 모델 로딩 | 평균 CER | 영어 용어 | 필수 표현 "
              f"| 지연 평균 ({SHORT_CLIP_MAX_S}초 이하 클립) | 가장 긴 클립 | 메모리 |",
              "|---|---|---|---|---|---|---|---|---|"]
    lines += [summary_row(d, keys) for d in results]
    lines.append("")

    for d in results[1:]:
        diffs = []
        for key in sorted(keys):
            b, r = base["by_key"][key], d["by_key"][key]
            if b["text"] != r["text"]:
                diffs.append((key, b, r))
        lines += [f"## {label(d)}: 기준과 다른 결과 {len(diffs)}/{len(keys)}건", ""]
        if diffs:
            lines += ["| 샘플 | 언어 | 모드 | 기준 | 이 장치 | CER 변화 |", "|---|---|---|---|---|---|"]
            for (sid, lang, mode), b, r in diffs:
                delta = "-" if b["cer"] is None or r["cer"] is None else f"{(r['cer'] - b['cer']) * 100:+.1f}%p"
                esc = lambda s: (s or "(빈 결과)").replace("|", "\\|")  # noqa: E731
                lines.append(f"| {sid} | {lang} | {mode} | {esc(b['text'])} | {esc(r['text'])} | {delta} |")
        lines.append("")

    text = "\n".join(lines)
    print(text)
    out = base["path"].parent / f"compare-{datetime.now():%Y%m%d-%H%M%S}.md"
    out.write_text(text, encoding="utf-8")
    print(f"보고서: {out}")


if __name__ == "__main__":
    main()
