#!/bin/sh
# Mac에서 장치·dtype별로 2.0 모델을 재고, 데스크톱 CUDA 결과와 비교한다 (설계 §6.6.3).
# 준비: spike/samples/ 와 기준 결과(spike/results/2.0-cuda-*.json)를 데스크톱에서 복사해 둔다.
# 실행 (voxt 폴더에서): sh spike/mac_benchmark.sh
# 서버(launchd)가 돌고 있으면 측정이 흔들리므로, 서버 설치 전에 하거나 잠시 내린다:
#   sudo launchctl bootout system/com.voxt.server
set -eu
cd "$(dirname "$0")/.."

BASE="$(ls -t spike/results/2.0-cuda-*.json 2>/dev/null | head -1 || true)"
[ -n "$BASE" ] || { echo "기준 결과가 없습니다: spike/results/2.0-cuda-*.json 을 데스크톱에서 복사하세요." >&2; exit 1; }
[ -n "$(ls spike/samples/*.wav 2>/dev/null)" ] || { echo "샘플이 없습니다: spike/samples/ 를 데스크톱에서 복사하세요." >&2; exit 1; }

run() {  # 장치 dtype
  echo; echo "======== $1 $2"
  uv run --project server python spike/transcribe_matrix.py --model 2.0 --device "$1" --dtype "$2" \
    || echo "!! $1 $2 실패 (위 오류 확인)"
}
MARK="$(mktemp)"  # 이 파일보다 새 결과만 비교에 넣는다
run mps bfloat16
run mps float16
run mps float32
run cpu float32

NEW="$(find spike/results -name '2.0-*.json' -newer "$MARK" | sort)"
rm -f "$MARK"
[ -n "$NEW" ] || { echo "새 결과가 없습니다 (모든 측정이 실패)." >&2; exit 1; }
echo; echo "======== 비교"
# shellcheck disable=SC2086
uv run --project server python spike/compare_results.py "$BASE" $NEW
