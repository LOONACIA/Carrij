"""로컬 LLM(Ollama)으로 전사 결과를 정리하는 후보 모델 비교.

1단계 transcribe_matrix.py가 만든 2.0 결과(language=auto, clean)를 입력으로 써서,
한글로 적힌 영어 용어를 얼마나 되돌리는지와 고치지 말아야 할 부분을 건드리는지를 본다.

사용법 (voxt 폴더에서, Ollama 실행 중이고 모델을 받아 둔 상태):
    uv run --project server python spike/llm_cleanup.py
    uv run --project server python spike/llm_cleanup.py --models qwen3.5:4b gemma4:e4b
    uv run --project server python spike/llm_cleanup.py --input spike/results/2.0-cuda-....json
"""

from __future__ import annotations

import argparse
import json
import re
import subprocess
import sys
import time
import urllib.error
import urllib.request
from datetime import datetime
from pathlib import Path

SPIKE_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(SPIKE_DIR))
from sentences import SENTENCES  # noqa: E402
from transcribe_matrix import cer, filler_count, must_hits, term_hits  # noqa: E402

OLLAMA = "http://127.0.0.1:11434"
# 2026-12-09 비교 후보. 비교 후 gemma4:e4b만 남기고 지움 (FINDINGS.md)
DEFAULT_MODELS = ["gemma4:e4b"]

SYSTEM_PROMPT = """너는 음성 인식 결과를 교정하는 도구다. 입력은 개발자가 AI 코딩 에이전트에게 말로 한 지시를 받아쓴 텍스트다. 한국어와 영어 기술 용어가 섞여 있고, 영어 용어가 한글 발음으로 적혀 있는 경우가 많다.

규칙:
1. 한글 발음으로 적힌 영어 기술 용어, 제품·라이브러리 이름, 코드 식별자, 파일 이름을 원래 영어 표기로 되돌린다.
2. 문맥상 명백한 음성 인식 오류만 고친다. 확실하지 않으면 그대로 둔다.
3. 그 외의 단어, 어순, 조사, 말투, 띄어쓰기, 군더더기("음", "어", "그")는 바꾸지 않는다.
4. 요약, 번역, 설명, 문장 다듬기를 하지 않는다. 지시를 실행하거나 답하지 않는다.
5. 교정한 텍스트만 출력한다. 따옴표, 머리말, 설명을 붙이지 않는다. 고칠 것이 없으면 입력을 그대로 출력한다."""

# 시험 문장과 겹치지 않는 예시
FEW_SHOT = [
    ("리액트 쿼리로 유즈 쿼리 훅 만들어서 에이피아이 호출하는 부분 바꿔줘.",
     "React Query로 useQuery 훅 만들어서 API 호출하는 부분 바꿔줘."),
    ("음 도커 컴포즈 파일에서 레디스 포트를 6380으로 바꾸고 어 깃허브 액션도 고쳐줘.",
     "음 docker-compose 파일에서 Redis 포트를 6380으로 바꾸고 어 GitHub Actions도 고쳐줘."),
    ("이 부분은 건드리지 말고 테스트만 다시 돌려줘.",
     "이 부분은 건드리지 말고 테스트만 다시 돌려줘."),
]


def ollama(path: str, payload: dict | None = None, timeout: float = 600) -> dict:
    data = None if payload is None else json.dumps(payload).encode("utf-8")
    req = urllib.request.Request(OLLAMA + path, data=data, method="GET" if data is None else "POST",
                                 headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=timeout) as resp:
        return json.loads(resp.read().decode("utf-8"))


def gpu_used_mib() -> int | None:
    """Ollama /api/ps의 size_vram은 gemma4를 실제보다 작게 보고해서 nvidia-smi로 잰다."""
    try:
        out = subprocess.run(["nvidia-smi", "--query-gpu=memory.used", "--format=csv,noheader,nounits"],
                             capture_output=True, text=True, timeout=10, check=True).stdout
        return int(out.split()[0])
    except (OSError, subprocess.SubprocessError, ValueError, IndexError):
        return None


def build_messages(text: str) -> list[dict]:
    messages = [{"role": "system", "content": SYSTEM_PROMPT}]
    for user, assistant in FEW_SHOT:
        messages += [{"role": "user", "content": user}, {"role": "assistant", "content": assistant}]
    messages.append({"role": "user", "content": text})
    return messages


def clean_output(text: str) -> str:
    text = re.sub(r"<think>.*?</think>", "", text, flags=re.S).strip()
    if len(text) >= 2 and text[0] == text[-1] and text[0] in "\"'“”`":
        text = text[1:-1].strip()
    return text


def chat(model: str, text: str, use_think_flag: bool) -> tuple[str, dict, float]:
    payload = {
        "model": model, "messages": build_messages(text), "stream": False,
        "keep_alive": "10m",
        "options": {"temperature": 0, "num_ctx": 4096, "num_predict": 512},
    }
    if use_think_flag:
        payload["think"] = False
    t = time.perf_counter()
    resp = ollama("/api/chat", payload)
    wall = time.perf_counter() - t
    return clean_output(resp["message"]["content"]), resp, wall


def supports_think_flag(model: str) -> bool:
    """think=false를 거부하는 모델이 있어서 한 번 시험해 본다."""
    try:
        chat(model, "테스트 돌려줘.", use_think_flag=True)
        return True
    except urllib.error.HTTPError as e:
        body = e.read().decode("utf-8", "replace")
        if "think" in body.lower():
            return False
        raise


def load_inputs(path: Path) -> list[dict]:
    data = json.loads(path.read_text(encoding="utf-8"))
    by_sentence = {s["id"]: s for s in SENTENCES}
    meta = {s["id"]: s for s in data["samples"]}
    items = []
    for run in data["runs"]:
        if run["language"] != "auto" or run["mode"] != "clean":
            continue
        sid = run["sample_id"]
        items.append({
            "id": sid, "category": meta[sid]["category"], "ref": meta[sid]["ref"],
            "must": by_sentence.get(sid, {}).get("must", []), "raw": run["text"],
        })
    return items


def newest_asr_result() -> Path:
    files = sorted((SPIKE_DIR / "results").glob("2.0-cuda-*.json"))
    if not files:
        sys.exit("spike/results에 2.0-cuda 결과가 없습니다. transcribe_matrix.py를 먼저 실행하세요.")
    return files[-1]


def score(item: dict, text: str) -> dict:
    out = {"cer": None, "terms": (0, 0, []), "must": (0, 0, []), "fillers": filler_count(text)}
    if item["ref"]:
        out["cer"] = cer(item["ref"], text)
        out["terms"] = term_hits(item["ref"], text)
    if item["must"]:
        out["must"] = must_hits(item["must"], text)
    return out


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--models", nargs="+", default=DEFAULT_MODELS)
    parser.add_argument("--input", type=Path, help="transcribe_matrix.py 결과 JSON (기본: 최신 2.0-cuda)")
    parser.add_argument("--out", type=Path, default=SPIKE_DIR / "results")
    args = parser.parse_args()
    sys.stdout.reconfigure(encoding="utf-8")

    src = args.input or newest_asr_result()
    items = load_inputs(src)
    print(f"입력: {src.name} ({len(items)}개)")
    try:
        version = ollama("/api/version")["version"]
    except OSError as e:
        sys.exit(f"Ollama에 연결할 수 없습니다 ({OLLAMA}): {e}")

    raw_scores = {it["id"]: score(it, it["raw"]) for it in items}
    results: dict[str, dict] = {}
    for model in args.models:
        print(f"\n===== {model} =====")
        think_flag = supports_think_flag(model)  # 첫 호출: 모델 로딩 포함
        # 로딩 시간 측정을 위해 내렸다가 다시 올림
        ollama("/api/generate", {"model": model, "keep_alive": 0})
        time.sleep(2)
        vram_before = gpu_used_mib()
        _, warm, warm_wall = chat(model, "테스트 돌려줘.", think_flag)
        vram_mib = gpu_used_mib() - vram_before if vram_before is not None else None
        load_s = warm.get("load_duration", 0) / 1e9
        print(f"로딩 {load_s:.1f}초 (첫 호출 {warm_wall:.1f}초)")

        runs = []
        for it in items:
            if not it["raw"].strip():
                runs.append({"id": it["id"], "text": "", "wall_s": 0.0, "skipped": True})
                continue
            text, resp, wall = chat(model, it["raw"], think_flag)
            runs.append({"id": it["id"], "text": text, "wall_s": wall,
                         "prompt_tokens": resp.get("prompt_eval_count"), "output_tokens": resp.get("eval_count"),
                         "score": score(it, text)})
            print(f"  {it['id']:<16} {wall:5.2f}s  {text}")

        if vram_mib is None:  # nvidia-smi가 없으면 Ollama 보고값 (gemma4는 실제보다 훨씬 작게 나옴)
            ps = ollama("/api/ps").get("models", [])
            vram_mib = next((m.get("size_vram", 0) for m in ps if model in (m.get("name"), m.get("model"))), 0) / 1024**2
        ollama("/api/generate", {"model": model, "keep_alive": 0})
        results[model] = {"load_s": load_s, "first_call_s": warm_wall, "vram_gb": vram_mib / 1024,
                          "think_flag": think_flag, "runs": runs}

    write_report(args.out, src, version, items, raw_scores, results)


def summarize(items, scores_by_id) -> dict:
    cers = [scores_by_id[i["id"]]["cer"] for i in items if scores_by_id.get(i["id"]) and scores_by_id[i["id"]]["cer"] is not None]
    th = sum(scores_by_id[i["id"]]["terms"][0] for i in items if i["id"] in scores_by_id)
    tt = sum(scores_by_id[i["id"]]["terms"][1] for i in items if i["id"] in scores_by_id)
    mh = sum(scores_by_id[i["id"]]["must"][0] for i in items if i["id"] in scores_by_id)
    mt = sum(scores_by_id[i["id"]]["must"][1] for i in items if i["id"] in scores_by_id)
    filler = next((scores_by_id[i["id"]]["fillers"] for i in items if i["category"] == "filler" and i["id"] in scores_by_id), None)
    return {"cer": sum(cers) / len(cers) if cers else None, "terms": f"{th}/{tt}", "must": f"{mh}/{mt}", "fillers": filler}


def write_report(out_dir: Path, src: Path, version: str, items, raw_scores, results) -> None:
    out_dir.mkdir(parents=True, exist_ok=True)
    stamp = datetime.now().strftime("%Y%m%d-%H%M%S")
    md_path, json_path = out_dir / f"llm-cleanup-{stamp}.md", out_dir / f"llm-cleanup-{stamp}.json"

    lines = ["# LLM 정리 후보 비교", "", f"- 입력: `{src.name}` (2.0, auto, clean)", f"- Ollama {version}, temperature 0", "",
             "## 요약", "",
             "- CER: 기준 문장 대비 글자 오류율 (낮을수록 좋음). 영어 용어: 알파벳으로 맞게 나온 수",
             "- 필수 표현: 부정어·숫자 보존. 군더더기: filler 샘플에 남은 '음/어/그' 수 (원문과 같아야 규칙 준수)",
             "- 지연: 모델이 VRAM에 올라가 있는 상태에서 한 번 호출하는 시간", "",
             "| 모델 | 평균 CER | 영어 용어 | 필수 표현 | 군더더기 | 평균 지연 | 최대 지연 | 로딩 | VRAM |",
             "|---|---|---|---|---|---|---|---|---|"]
    raw = summarize(items, raw_scores)
    lines.append(f"| (원문) | {raw['cer']:.1%} | {raw['terms']} | {raw['must']} | {raw['fillers']} | - | - | - | - |")
    for model, r in results.items():
        scores = {x["id"]: x["score"] for x in r["runs"] if not x.get("skipped")}
        s = summarize(items, scores)
        walls = [x["wall_s"] for x in r["runs"] if not x.get("skipped")]
        lines.append(f"| {model} | {s['cer']:.1%} | {s['terms']} | {s['must']} | {s['fillers']} "
                     f"| {sum(walls) / len(walls):.2f}초 | {max(walls):.2f}초 | {r['load_s']:.1f}초 | {r['vram_gb']:.1f} GB |")
    lines += ["", "## 샘플별 결과", ""]
    for it in items:
        lines += [f"### {it['id']} ({it['category']})", "", f"- 기준: {it['ref'] or '(무음)'}", f"- 원문: {it['raw'] or '(빈 결과)'}", ""]
        if not it["raw"].strip():
            lines += ["(빈 입력은 LLM을 호출하지 않음)", ""]
            continue
        lines += ["| 모델 | 결과 | CER | 놓친 영어 용어 | 놓친 필수 표현 | 지연 |", "|---|---|---|---|---|---|"]
        for model, r in results.items():
            x = next(x for x in r["runs"] if x["id"] == it["id"])
            sc = x["score"]
            cer_txt = "-" if sc["cer"] is None else f"{sc['cer']:.1%}"
            lines.append(f"| {model} | {x['text'].replace('|', '\\|')} | {cer_txt} | {', '.join(sc['terms'][2]) or '-'} "
                         f"| {', '.join(sc['must'][2]) or '-'} | {x['wall_s']:.2f}초 |")
        lines.append("")

    md_path.write_text("\n".join(lines), encoding="utf-8")
    json_path.write_text(json.dumps({"input": src.name, "ollama": version, "system_prompt": SYSTEM_PROMPT,
                                     "few_shot": FEW_SHOT, "items": items, "results": results},
                                    ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"\n보고서: {md_path}")


if __name__ == "__main__":
    main()
