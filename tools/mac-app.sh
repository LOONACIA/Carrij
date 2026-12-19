#!/bin/sh
# Mac 앱 번들(carrij.app)을 만든다. 서버(server/carrij-server)와 서버 감시 프로그램(carrij-watch)이 함께 들어간다.
#   sh tools/mac-app.sh [출력 폴더]      (기본: out/mac → out/mac/carrij.app)
# 앱과 서버는 각각 .NET 런타임을 넣어 publish한다 (Windows 배포와 같은 배치). 런타임을 넣지 않으면 터미널(DOTNET_ROOT)에서
# 열 때만 실행되고 Finder·Spotlight·로그인 자동 실행에서는 바로 끝난다 (종료 코드 131).
# 서명은 이 컴퓨터용(ad-hoc)이라 다시 만들 때마다 macOS가 마이크·손쉬운 사용 권한을 새로 물을 수 있다.
set -eu
root=$(cd "$(dirname "$0")/.." && pwd)
out=${1:-$root/out/mac}
app="$out/carrij.app"
rm -rf "$app"
mkdir -p "$app/Contents/MacOS"
rid=osx-$(uname -m | sed 's/x86_64/x64/')
dotnet publish "$root/app/Carrij.MacApp" -c Release -r "$rid" --self-contained -p:CarrijSkipServer=true -o "$app/Contents/MacOS"
dotnet publish "$root/server/Carrij.Server" -c Release -r "$rid" --self-contained -o "$app/Contents/MacOS/server"
mv "$app/Contents/MacOS/Info.plist" "$app/Contents/Info.plist"
codesign --force --deep --sign - "$app"
echo "$app"
