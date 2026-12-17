#!/bin/sh
# Mac에 voxt 원격 서버를 설치한다: 설정 파일(토큰) 생성, launchd 사용자 서비스(LaunchAgent) 등록.
# 이 스크립트는 서버 빌드(voxt-server와 라이브러리) 폴더 안에 있고, 그 자리에서 서비스로 돌린다.
# 일반 사용자로 실행하고 sudo가 필요 없다 (예전 시스템 서비스가 남아 있으면 그것을 지울 때만 한 번 묻는다).
# 다시 실행해도 된다 (설정 파일은 그대로 둠).
# 시험용으로 다른 서비스를 따로 띄울 때만: VOXT_LABEL(서비스 이름), VOXT_SERVER_ENV(설정 파일)
set -eu
. "$(dirname "$0")/messages.sh"

LABEL="${VOXT_LABEL:-com.voxt.server}"
PLIST="$HOME/Library/LaunchAgents/$LABEL.plist"
OLD_PLIST="/Library/LaunchDaemons/$LABEL.plist"  # 예전 설치(시스템 서비스, sudo 필요)
HERE="$(cd "$(dirname "$0")" && pwd)"
CONFIG="${VOXT_SERVER_ENV:-$HOME/.config/voxt/server.env}"
CONFIG_DIR="$(dirname "$CONFIG")"
LOG="$HOME/Library/Logs/$LABEL.log"
[ "$LABEL" != "com.voxt.server" ] || LOG="$HOME/Library/Logs/voxt-server.log"

[ "$(uname -s)" = "Darwin" ] && [ "$(uname -m)" = "arm64" ] || { msg "Apple Silicon Mac에서만 실행합니다." "This script requires a Mac with Apple silicon." >&2; exit 1; }
[ "$(id -u)" -ne 0 ] || { msg "sudo 없이 일반 사용자로 실행하세요 (서비스가 이 사용자로 돈다)." "Run this without sudo. The service runs as the current user." >&2; exit 1; }
DOMAIN="gui/$(id -u)"
[ -f "$HERE/voxt-server" ] || { msg "$HERE/voxt-server가 없습니다. 서버 빌드 폴더 안의 install.sh를 실행하세요." "Can't find $HERE/voxt-server. Run install.sh from the server build folder." >&2; exit 1; }

# Windows에서 만든 압축은 실행 권한이 빠질 수 있다. 브라우저로 받은 파일은 격리 표시가 붙어 서명 없는 실행 파일이 막힌다
chmod +x "$HERE/voxt-server" "$HERE"/*.sh
xattr -dr com.apple.quarantine "$HERE" 2>/dev/null || true
version=$("$HERE/voxt-server" --version) || version=""
msg "== 1/3 서버 확인: $version" "== 1/3 Checking the server: $version"

msg "== 2/3 설정 파일: $CONFIG" "== 2/3 Configuration file: $CONFIG"
mkdir -p "$CONFIG_DIR"
if [ ! -f "$CONFIG" ]; then
  umask 077
  cat > "$CONFIG" <<CONF
# voxt 원격 서버 설정. 바꾼 뒤: launchctl kickstart -k gui/\$(id -u)/$LABEL
VOXT_TOKEN=$(openssl rand -hex 24)
# 처음 쓸 모델. 그 뒤로는 PC의 voxt 설정 창 모델 칸(또는 voxt-server set-model)에서 고른 것이 앞선다
VOXT_MODEL=2.0
# 같은 네트워크에 보일 이름. 비우면 컴퓨터 이름
VOXT_NAME=
# auto(WebGPU, 안 되면 CPU) | webgpu | cpu. 인코더를 돌릴 곳 (디코더는 늘 CPU, docs/DECISIONS.md)
VOXT_DEVICE=auto
VOXT_HOST=0.0.0.0
VOXT_PORT=8765
CONF
  msg "   새 토큰을 만들었습니다." "   Created a new token."
else
  msg "   이미 있어 그대로 둡니다." "   Keeping the existing file."
fi
chmod 600 "$CONFIG"
chmod +x "$HERE/run-server.sh"

# 예전 설치의 시스템 서비스(LaunchDaemon)를 지운다. 같은 포트를 쓰므로 둘이 함께 돌 수 없다
if [ -f "$OLD_PLIST" ]; then
  msg "== 예전 시스템 서비스를 지웁니다 (이번 한 번만 sudo): $OLD_PLIST" "== Removing the old system service (sudo required once): $OLD_PLIST"
  sudo launchctl bootout "system/$LABEL" 2>/dev/null || true
  sudo rm -f "$OLD_PLIST"
fi

msg "== 3/3 launchd 서비스 등록: $PLIST" "== 3/3 Registering the launchd service: $PLIST"
# LaunchAgent: 이 사용자가 로그인해 있는 동안 돈다 (FileVault가 켜진 Mac은 시스템 서비스도 로그인해야 떴다).
# 로그아웃하지 않으면 화면을 잠그거나 SSH로만 써도 계속 돈다. 비정상 종료면 다시 띄운다
mkdir -p "$(dirname "$PLIST")"
TMP="$(mktemp)"
cat > "$TMP" <<PL
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>$LABEL</string>
  <key>ProgramArguments</key>
  <array><string>$HERE/run-server.sh</string></array>
  <key>WorkingDirectory</key><string>$HERE</string>
  <key>EnvironmentVariables</key>
  <dict>
    <key>PATH</key><string>/usr/bin:/bin:/usr/sbin:/sbin</string>
    <key>VOXT_SERVER_ENV</key><string>$CONFIG</string>
  </dict>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key>
  <dict><key>SuccessfulExit</key><false/></dict>
  <key>ThrottleInterval</key><integer>10</integer>
  <key>ProcessType</key><string>Interactive</string>
  <key>StandardOutPath</key><string>$LOG</string>
  <key>StandardErrorPath</key><string>$LOG</string>
</dict>
</plist>
PL
plutil -lint "$TMP" >/dev/null
mv "$TMP" "$PLIST"
chmod 644 "$PLIST"

if launchctl print "$DOMAIN" >/dev/null 2>&1; then
  launchctl bootout "$DOMAIN/$LABEL" 2>/dev/null || true
  # bootout은 서비스가 다 내려가기 전에 돌아온다. 그 사이에 bootstrap하면 "5: Input/output error"로 실패한다.
  # launchd는 SIGTERM 뒤 20초 기다렸다 SIGKILL하므로 넉넉히 30초까지 기다린다
  i=0
  while launchctl print "$DOMAIN/$LABEL" >/dev/null 2>&1; do
    i=$((i + 1))
    [ "$i" -le 30 ] || { msg "이전 서비스가 30초 안에 내려가지 않았습니다. 잠시 뒤 다시 실행하세요." "The previous service didn't stop within 30 seconds. Wait a moment and try again." >&2; exit 1; }
    sleep 1
  done
  launchctl bootstrap "$DOMAIN" "$PLIST"
  STARTED=1
else
  # 이 사용자가 Mac에 로그인해 있지 않다 (SSH만 접속): 다음 로그인 때 시작된다
  STARTED=0
fi

. "$CONFIG"
echo
if [ "$STARTED" -eq 1 ]; then
  msg "완료. 상태 확인: . $CONFIG && curl -H \"Authorization: Bearer \$VOXT_TOKEN\" http://127.0.0.1:${VOXT_PORT}/health" "Done. Check the server status: . $CONFIG && curl -H \"Authorization: Bearer \$VOXT_TOKEN\" http://127.0.0.1:$VOXT_PORT/health"
else
  msg "등록했습니다. 이 사용자가 Mac에 로그인하면 시작됩니다 (지금은 로그인한 세션이 없음)." "Service registered. It will start when this user logs in to the Mac. There's no active session now."
fi
msg "로그: $LOG" "Log: $LOG"
msg "Mac이 정전 뒤 저절로 켜지게 하려면 (선택, sudo): sudo pmset -a autorestart 1" "Optional: To restart your Mac automatically after a power outage, run sudo pmset -a autorestart 1"
echo
msg "Windows PC 연결: voxt 설정 창의 '음성 인식 서버'에서 '원격 서버' → '찾기' → 이 Mac을 골라 '연결'." "To connect a Windows PC, open voxt Settings. Under Speech recognition server, select Remote server → Find. Choose this Mac and select Connect."
msg "그 화면의 명령(sh $HERE/pair.sh --accept …)을 이 Mac 터미널에 붙여 넣거나, 'sh $HERE/pair.sh'가 보여 주는 코드를 입력한다." "Paste the command (sh $HERE/pair.sh --accept …) from that screen into Terminal on this Mac, or enter the code shown by 'sh $HERE/pair.sh'."
