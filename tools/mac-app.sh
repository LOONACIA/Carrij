#!/bin/sh
# Mac 앱 번들(voxt.app)을 만든다. 서버(server/voxt-server)와 서버 감시 프로그램(voxt-watch)이 함께 들어간다.
#   sh tools/mac-app.sh [출력 폴더]      (기본: out/mac → out/mac/voxt.app)
# 실행하려면 .NET 10 런타임이 있어야 한다 (런타임을 넣은 배포 묶음은 아직 없음).
# 서명은 이 컴퓨터용(ad-hoc)이라 다시 만들 때마다 macOS가 마이크·손쉬운 사용 권한을 새로 물을 수 있다.
set -eu
root=$(cd "$(dirname "$0")/.." && pwd)
out=${1:-$root/out/mac}
app="$out/voxt.app"
rm -rf "$app"
mkdir -p "$app/Contents/MacOS"
dotnet build "$root/app/Voxt.MacApp" -c Release -o "$app/Contents/MacOS"
mv "$app/Contents/MacOS/Info.plist" "$app/Contents/Info.plist"
codesign --force --deep --sign - "$app"
echo "$app"
