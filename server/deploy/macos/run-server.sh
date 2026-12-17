#!/bin/sh
# launchd가 실행하는 voxt 서버 시작 스크립트. 설정은 ~/.config/voxt/server.env에서 읽는다.
# 토큰을 plist(누구나 읽을 수 있음)에 두지 않으려고 따로 둔다.
set -eu

HERE="$(cd "$(dirname "$0")" && pwd)"
CONFIG="${VOXT_SERVER_ENV:-$HOME/.config/voxt/server.env}"

if [ ! -r "$CONFIG" ]; then
  echo "설정 파일이 없습니다: $CONFIG (install.sh를 먼저 실행하세요)" >&2
  exit 0  # 정상 종료로 끝내야 launchd(KeepAlive: 비정상 종료만 재시작)가 10초마다 다시 실행하지 않는다
fi
. "$CONFIG"

# VOXT_TOKEN은 선택: 있으면 페어링한 기기 토큰과 함께 이 토큰도 받는다 (curl 확인용, 이전 설정 호환)
if [ -n "${VOXT_TOKEN:-}" ]; then export VOXT_TOKEN; fi
# VOXT_UPDATE_BASE는 시험용: 앱의 "서버 업데이트"가 받을 곳 (기본은 GitHub 최신 릴리스, 설계 §6.7)
if [ -n "${VOXT_UPDATE_BASE:-}" ]; then export VOXT_UPDATE_BASE; fi

# --remote: mDNS로 LAN에 알리고 페어링한 기기를 받는다. 서버 ID·기기 목록은 ~/.config/voxt/ (설계 §6.7)
# 모델은 처음 실행할 때 ~/.cache/voxt/models/로 받는다 (약 1.7GB)
# 서버가 도는 동안 Mac이 잠들지 않게 한다 (sudo 없이: pmset 대신 caffeinate. 화면은 꺼져도 된다).
# -w: exec 뒤 이 PID가 voxt-server가 되므로 서버가 끝나면 caffeinate도 끝난다. 신호는 서버가 직접 받는다
/usr/bin/caffeinate -ims -w $$ &
# VOXT_STATE_DIR: 서버 ID·기기 목록 폴더 (기본 ~/.config/voxt. 시험용 서버를 따로 띄울 때)
exec "$HERE/voxt-server" --remote ${VOXT_STATE_DIR:+--state-dir "$VOXT_STATE_DIR"} \
  --name "${VOXT_NAME:-}" \
  --model "${VOXT_MODEL:-2.0}" \
  --device "${VOXT_DEVICE:-auto}" \
  --host "${VOXT_HOST:-0.0.0.0}" \
  --port "${VOXT_PORT:-8765}"
