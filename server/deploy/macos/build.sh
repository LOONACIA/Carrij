#!/bin/sh
# Mac에서 저장소의 서버를 빌드해 설치 폴더(기본 ~/voxt-server)에 둔다. .NET 10 SDK가 필요하다.
#   sh server/deploy/macos/build.sh [설치 폴더]
# 처음이면 이어서 그 폴더의 install.sh를 실행한다. 이미 이 폴더를 서비스로 돌리고 있으면 새 빌드로 다시 띄운다.
set -eu
export DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1

HERE="$(cd "$(dirname "$0")" && pwd)"
REPO="$(cd "$HERE/../../.." && pwd)"
OUT="${1:-$HOME/voxt-server}"

DOTNET="$(command -v dotnet || true)"
[ -n "$DOTNET" ] || [ ! -x "$HOME/.dotnet/dotnet" ] || DOTNET="$HOME/.dotnet/dotnet"
[ -n "$DOTNET" ] || { echo ".NET SDK가 없습니다: https://dot.net/v1/dotnet-install.sh --channel 10.0" >&2; exit 1; }
"$DOTNET" --list-sdks | grep -q '^1[0-9]\.' || { echo ".NET 10 이상 SDK가 필요합니다 (지금: $("$DOTNET" --list-sdks | tr '\n' ' '))" >&2; exit 1; }

# 돌고 있는 서버가 쓰는 파일을 덮어쓰지 않도록 옆 폴더에 빌드한 뒤 폴더째 바꾼다
rm -rf "$OUT.new"
"$DOTNET" publish "$REPO/server/Voxt.Server" -c Release -r osx-arm64 --self-contained -o "$OUT.new" -nologo -v quiet
chmod +x "$OUT.new/voxt-server" "$OUT.new"/*.sh
rm -rf "$OUT.old"
[ ! -d "$OUT" ] || mv "$OUT" "$OUT.old"
mv "$OUT.new" "$OUT"
# $OUT.old는 다음 빌드 때 지운다: 돌고 있는 서버가 다시 시작하기 전까지 거기서 라이브러리를 더 읽을 수 있다

echo "빌드했습니다: $OUT ($("$OUT/voxt-server" --version))"
AGENT="$HOME/Library/LaunchAgents/com.voxt.server.plist"
if [ -f "$AGENT" ] && grep -q "$OUT/run-server.sh" "$AGENT" && launchctl print "gui/$(id -u)/com.voxt.server" >/dev/null 2>&1; then
  launchctl kickstart -k "gui/$(id -u)/com.voxt.server"
  echo "서비스를 새 빌드로 다시 띄웠습니다."
elif [ -f /Library/LaunchDaemons/com.voxt.server.plist ]; then
  echo "예전 설치(시스템 서비스)입니다. 사용자 서비스로 옮기기: sh $OUT/install.sh (예전 것을 지울 때 한 번 sudo)"
else
  echo "서비스 설치(또는 이 폴더로 옮기기): sh $OUT/install.sh"
fi
