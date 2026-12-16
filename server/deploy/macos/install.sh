#!/bin/sh
# Mac에 voxt 원격 서버를 설치한다: 설정 파일(토큰) 생성, launchd 서비스 등록, 잠자기 끄기.
# 이 스크립트는 서버 빌드(voxt-server와 라이브러리) 폴더 안에 있고, 그 자리에서 서비스로 돌린다.
# 일반 사용자로 실행한다 (필요한 곳에서만 sudo를 부른다). 다시 실행해도 된다 (설정 파일은 그대로 둠).
set -eu

LABEL="com.voxt.server"
PLIST="/Library/LaunchDaemons/$LABEL.plist"
HERE="$(cd "$(dirname "$0")" && pwd)"
CONFIG_DIR="$HOME/.config/voxt"
CONFIG="$CONFIG_DIR/server.env"
LOG="$HOME/Library/Logs/voxt-server.log"

[ "$(uname -s)" = "Darwin" ] && [ "$(uname -m)" = "arm64" ] || { echo "Apple Silicon Mac에서만 실행합니다." >&2; exit 1; }
[ "$(id -u)" -ne 0 ] || { echo "sudo 없이 일반 사용자로 실행하세요 (서비스가 이 사용자로 돈다)." >&2; exit 1; }
[ -f "$HERE/voxt-server" ] || { echo "$HERE/voxt-server가 없습니다. 서버 빌드 폴더 안의 install.sh를 실행하세요." >&2; exit 1; }

# Windows에서 만든 압축은 실행 권한이 빠질 수 있다. 브라우저로 받은 파일은 격리 표시가 붙어 서명 없는 실행 파일이 막힌다
chmod +x "$HERE/voxt-server" "$HERE"/*.sh
xattr -dr com.apple.quarantine "$HERE" 2>/dev/null || true
echo "== 1/4 서버 확인: $("$HERE/voxt-server" --version)"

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
# auto(WebGPU, 안 되면 CPU) | webgpu | cpu. 인코더를 돌릴 곳 (디코더는 늘 CPU, docs/DECISIONS.md)
VOXT_DEVICE=auto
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
  <key>WorkingDirectory</key><string>$HERE</string>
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
# bootout은 서비스가 다 내려가기 전에 돌아온다. 그 사이에 bootstrap하면 "5: Input/output error"로 실패한다.
# launchd는 SIGTERM 뒤 20초 기다렸다 SIGKILL하므로 넉넉히 30초까지 기다린다
i=0
while launchctl print "system/$LABEL" >/dev/null 2>&1; do
  i=$((i + 1))
  [ "$i" -le 30 ] || { echo "이전 서비스가 30초 안에 내려가지 않았습니다. 잠시 뒤 다시 실행하세요." >&2; exit 1; }
  sleep 1
done
sudo launchctl bootstrap system "$PLIST"

echo "== 4/4 잠자기 끄기 (sudo pmset): 잠자기·디스크 잠자기 끔, 정전 후 자동 켜짐"
sudo pmset -a sleep 0 disksleep 0 autorestart 1

. "$CONFIG"
echo
echo "완료. 상태 확인: . $CONFIG && curl -H \"Authorization: Bearer \$VOXT_TOKEN\" http://127.0.0.1:${VOXT_PORT}/health"
echo "로그: $LOG"
echo
echo "Windows PC 연결: 이 Mac에서 'sh $HERE/pair.sh'를 실행해 코드를 받고,"
echo "voxt 설정 창의 '음성 인식 서버'에서 '원격 서버' → '찾기' → 이 Mac을 골라 '연결' → 코드를 입력한다."
