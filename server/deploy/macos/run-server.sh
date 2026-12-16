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

# VOXT_TOKEN은 선택: 있으면 페어링한 기기 토큰과 함께 이 토큰도 받는다 (curl 확인용, 이전 설정 호환)
if [ -n "${VOXT_TOKEN:-}" ]; then export VOXT_TOKEN; fi
export PYTORCH_ENABLE_MPS_FALLBACK=1  # MPS가 지원하지 않는 연산은 CPU로

# --remote: mDNS로 LAN에 알리고 페어링한 기기를 받는다. 서버 ID·기기 목록은 ~/.config/voxt/ (설계 §6.7)
exec "$SERVER_DIR/.venv/bin/python" -m voxt_server --remote \
  --name "${VOXT_NAME:-}" \
  --model "${VOXT_MODEL:-2.0}" \
  --device "${VOXT_DEVICE:-auto}" \
  --dtype "${VOXT_DTYPE:-auto}" \
  --host "${VOXT_HOST:-0.0.0.0}" \
  --port "${VOXT_PORT:-8765}"
