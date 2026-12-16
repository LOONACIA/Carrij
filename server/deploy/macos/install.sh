#!/bin/sh
# Mac에 voxt 원격 서버를 설치한다: 의존성 설치, 설정 파일(토큰) 생성, launchd 서비스 등록, 잠자기 끄기.
# 일반 사용자로 실행한다 (필요한 곳에서만 sudo를 부른다). 다시 실행해도 된다 (설정 파일은 그대로 둠).
set -eu

LABEL="com.voxt.server"
PLIST="/Library/LaunchDaemons/$LABEL.plist"
HERE="$(cd "$(dirname "$0")" && pwd)"
SERVER_DIR="$(cd "$HERE/../.." && pwd)"
CONFIG_DIR="$HOME/.config/voxt"
CONFIG="$CONFIG_DIR/server.env"
LOG="$HOME/Library/Logs/voxt-server.log"

[ "$(uname -s)" = "Darwin" ] && [ "$(uname -m)" = "arm64" ] || { echo "Apple Silicon Mac에서만 실행합니다." >&2; exit 1; }
[ "$(id -u)" -ne 0 ] || { echo "sudo 없이 일반 사용자로 실행하세요 (서비스가 이 사용자로 돈다)." >&2; exit 1; }
command -v uv >/dev/null 2>&1 || { echo "uv가 필요합니다: curl -LsSf https://astral.sh/uv/install.sh | sh" >&2; exit 1; }

echo "== 1/4 의존성 설치 (uv.lock 그대로)"
(cd "$SERVER_DIR" && uv sync --locked)

echo "== 2/4 설정 파일: $CONFIG"
mkdir -p "$CONFIG_DIR"
if [ ! -f "$CONFIG" ]; then
  umask 077
  cat > "$CONFIG" <<CONF
# voxt 원격 서버 설정. 바꾼 뒤: sudo launchctl kickstart -k system/$LABEL
VOXT_TOKEN=$(openssl rand -hex 24)
VOXT_MODEL=2.0
# 같은 네트워크에 보일 이름. 비우면 컴퓨터 이름
VOXT_NAME=
# auto(MPS 있으면 MPS) | mps | cpu. 측정해 보니 auto(MPS·bfloat16)가 가장 빠르고 결과도 같다 (docs/DECISIONS.md)
VOXT_DEVICE=auto
VOXT_DTYPE=auto
VOXT_HOST=0.0.0.0
VOXT_PORT=8765
CONF
  echo "   새 토큰을 만들었습니다."
else
  echo "   이미 있어 그대로 둡니다."
fi
chmod 600 "$CONFIG"
chmod +x "$HERE/run-server.sh"

echo "== 3/4 launchd 서비스 등록: $PLIST (sudo)"
# LaunchDaemon: 로그인하지 않아도 부팅 때 시작한다. UserName으로 이 사용자 권한·홈(모델 캐시)을 쓴다
TMP="$(mktemp)"
cat > "$TMP" <<PL
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>$LABEL</string>
  <key>UserName</key><string>$(id -un)</string>
  <key>ProgramArguments</key>
  <array><string>$HERE/run-server.sh</string></array>
  <key>WorkingDirectory</key><string>$SERVER_DIR</string>
  <key>EnvironmentVariables</key>
  <dict>
    <key>HOME</key><string>$HOME</string>
    <key>PATH</key><string>/usr/bin:/bin:/usr/sbin:/sbin</string>
  </dict>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key>
  <dict><key>SuccessfulExit</key><false/></dict>
  <key>ThrottleInterval</key><integer>10</integer>
  <key>StandardOutPath</key><string>$LOG</string>
  <key>StandardErrorPath</key><string>$LOG</string>
</dict>
</plist>
PL
plutil -lint "$TMP" >/dev/null
sudo install -m 644 -o root -g wheel "$TMP" "$PLIST"
rm -f "$TMP"
sudo launchctl bootout "system/$LABEL" 2>/dev/null || true
sudo launchctl bootstrap system "$PLIST"

echo "== 4/4 잠자기 끄기 (sudo pmset): 잠자기·디스크 잠자기 끔, 정전 후 자동 켜짐"
sudo pmset -a sleep 0 disksleep 0 autorestart 1

. "$CONFIG"
echo
echo "완료. 상태 확인: curl -H \"Authorization: Bearer \$VOXT_TOKEN\" http://127.0.0.1:${VOXT_PORT}/health"
echo "로그: $LOG"
echo
echo "Windows PC 연결: 이 Mac에서 'sh $HERE/pair.sh'를 실행해 코드를 받고,"
echo "voxt 설정 창의 '음성 인식 서버' → '바꾸기'에서 이 Mac을 골라 코드를 입력한다."
