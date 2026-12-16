#!/bin/sh
# launchd가 실행하는 voxt 서버 시작 스크립트. 설정은 ~/.config/voxt/server.env에서 읽는다.
# 토큰을 plist(누구나 읽을 수 있음)에 두지 않으려고 따로 둔다.
set -eu

SERVER_DIR="$(cd "$(dirname "$0")/../.." && pwd)"
CONFIG="${VOXT_SERVER_ENV:-$HOME/.config/voxt/server.env}"

if [ ! -r "$CONFIG" ]; then
  echo "설정 파일이 없습니다: $CONFIG (install.sh를 먼저 실행하세요)" >&2
  exit 0  # 정상 종료로 끝내야 launchd(KeepAlive: 비정상 종료만 재시작)가 10초마다 다시 실행하지 않는다
fi
. "$CONFIG"

: "${VOXT_TOKEN:?server.env에 VOXT_TOKEN이 필요합니다}"
export VOXT_TOKEN
export PYTORCH_ENABLE_MPS_FALLBACK=1  # MPS가 지원하지 않는 연산은 CPU로

exec "$SERVER_DIR/.venv/bin/python" -m voxt_server \
  --model "${VOXT_MODEL:-2.0}" \
  --device "${VOXT_DEVICE:-auto}" \
  --dtype "${VOXT_DTYPE:-auto}" \
  --host "${VOXT_HOST:-0.0.0.0}" \
  --port "${VOXT_PORT:-8765}"
