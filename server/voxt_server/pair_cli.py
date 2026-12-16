"""`python -m voxt_server pair`: 원격 서버에 기기를 페어링하는 코드를 보여 준다 (설계 §6.7).

실행 중인 서버와 직접 통신하지 않는다. 상태 폴더에 코드를 쓰고, 서버가 그 코드로 페어링하면 남기는 표시를 기다린다.
"""

from __future__ import annotations

import argparse
import sys
import time
from datetime import datetime
from pathlib import Path

from .pairing import CODE_TTL_S, StateDir, StateFileError, default_state_dir


def _when(ts: float | None) -> str:
    return datetime.fromtimestamp(ts).strftime("%Y-%m-%d %H:%M") if ts else "-"


def main(argv: list[str]) -> int:
    p = argparse.ArgumentParser(prog="voxt_server pair", description=__doc__,
                                formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--state-dir", type=Path, help="서버의 --state-dir과 같게")
    p.add_argument("--list", action="store_true", help="페어링한 기기 목록")
    p.add_argument("--remove", metavar="이름", help="이 기기의 연결을 끊는다 (이름 또는 ID)")
    args = p.parse_args(argv)
    state = StateDir(args.state_dir or default_state_dir())
    try:
        return _run(state, args)
    except StateFileError as e:
        print(e, file=sys.stderr)
        return 1


def _run(state: StateDir, args: argparse.Namespace) -> int:
    if args.list:
        devices = state.devices()
        if not devices:
            print("페어링한 기기가 없습니다.")
        for d in devices:
            print(f"{d.name}  (ID {d.id}, 페어링 {_when(d.paired_at)}, 마지막 사용 {_when(d.last_seen)})")
        return 0

    if args.remove:
        removed = state.remove_device(args.remove)
        if not removed:
            print(f"'{args.remove}' 기기가 없습니다. --list로 확인하세요.")
            return 1
        for d in removed:
            print(f"연결을 끊었습니다: {d.name} (ID {d.id})")
        return 0

    code = state.open_pairing()
    spaced = " ".join(code[:3]) + "   " + " ".join(code[3:])
    print()
    print(f"    {spaced}")
    print()
    print(f"voxt 설정 창의 '음성 인식 서버'를 '원격 서버'로 바꾸고 '찾기'에서 이 서버를 골라 위 코드를 입력하세요. ({CODE_TTL_S // 60}분 동안 유효)")
    print("서버가 실행 중이어야 합니다. 그만두려면 Ctrl+C.", flush=True)
    try:
        while True:
            time.sleep(0.5)
            current = state.pairing_state()
            if current is None:
                print("코드가 여러 번 틀렸거나 만료돼 폐기됐습니다. 다시 실행하세요.")
                return 1
            if current.get("used_by"):
                state.close_pairing()
                print(f"연결됨: {current['used_by']}")
                return 0
            if time.time() > current.get("expires", 0):
                state.close_pairing()
                print("코드가 만료됐습니다. 다시 실행하세요.")
                return 1
    except KeyboardInterrupt:
        state.close_pairing()
        print("\n페어링을 닫았습니다.")
        return 130
