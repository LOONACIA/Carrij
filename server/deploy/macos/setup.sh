#!/bin/sh
# voxt 원격 서버를 GitHub Release에서 받아 Mac에 설치하거나 업데이트한다 (설계 §7.2). 저장소나 .NET이 필요 없다.
#   curl -fsSL https://github.com/LOONACIA/voxt/releases/latest/download/voxt-server-setup.sh | sh
# 처음이면 서비스를 등록하고 바로 페어링 코드를 보여 준다. 다시 실행하면 새 버전으로 바꾸고 서비스를 다시 띄운다
# (설정·토큰·페어링한 기기·모델은 그대로). sudo가 필요 없다 (예전 시스템 서비스를 지울 때만 한 번).
#   VOXT_DIR      설치 폴더 (기본 ~/voxt-server)
#   VOXT_RELEASE  받을 곳 (기본 최신 릴리스. 예: https://github.com/LOONACIA/voxt/releases/download/v0.1.0)
#   VOXT_MODEL    서버가 쓸 모델 (2.0|nano). PC의 voxt가 복사해 준 명령에 들어 있다. 나중에는 PC 설정 창의 모델 칸에서 바꾼다
#   VOXT_PAIR     PC의 voxt가 복사해 준 명령에 든 비밀값. 있으면 코드 없이 그 PC와 연결한다 (설계 §6.7)
#                 예: curl -fsSL …/voxt-server-setup.sh | VOXT_PAIR=… sh
set -eu

# curl | sh로 실행할 때는 아직 messages.sh가 없다.
language=${VOXT_LANG:-${LC_ALL:-${LC_MESSAGES:-${LANG:-}}}}
if [ -z "$language" ] && [ "$(uname 2>/dev/null || :)" = Darwin ]; then
  language=$(defaults read -g AppleLanguages 2>/dev/null | awk -F '[^a-zA-Z]+' '{for (i=1;i<=NF;i++) if ($i != "") {print $i; exit}}' || :)
  if [ -z "$language" ]; then language=$(defaults read -g AppleLocale 2>/dev/null || :); fi
fi
case $language in
  [kK][oO]*) VOXT_LANG=ko ;;
  *) VOXT_LANG=en ;;
esac
export VOXT_LANG

msg() {
  if [ "$VOXT_LANG" = ko ]; then printf '%s\n' "$1"; else printf '%s\n' "$2"; fi
}

PAIR="${VOXT_PAIR:-}"
OUT="${VOXT_DIR:-$HOME/voxt-server}"
BASE="${VOXT_RELEASE:-https://github.com/LOONACIA/voxt/releases/latest/download}"
ASSET="voxt-server-macos-arm64.tar.gz"
LABEL="com.voxt.server"

[ "$(uname -s)" = "Darwin" ] && [ "$(uname -m)" = "arm64" ] || { msg "Apple Silicon Mac에서만 설치합니다." "Installation requires a Mac with Apple silicon." >&2; exit 1; }
[ "$(id -u)" -ne 0 ] || { msg "sudo 없이 일반 사용자로 실행하세요." "Run this as a regular user without sudo." >&2; exit 1; }

FIRST=1
[ -f "$HOME/Library/LaunchAgents/$LABEL.plist" ] || [ -f "/Library/LaunchDaemons/$LABEL.plist" ] && FIRST=0

TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
msg "== 받는 중: $BASE/$ASSET" "== Downloading: $BASE/$ASSET"
curl -fL --progress-bar -o "$TMP/$ASSET" "$BASE/$ASSET"
curl -fsSL -o "$TMP/$ASSET.sha256" "$BASE/$ASSET.sha256"
(cd "$TMP" && shasum -a 256 -c "$ASSET.sha256" >/dev/null) || { msg "받은 파일의 해시가 맞지 않습니다. 다시 실행하세요." "The downloaded file doesn't match its checksum. Try again." >&2; exit 1; }

# 돌고 있는 서버가 쓰는 파일을 덮어쓰지 않도록 옆 폴더에 푼 뒤 폴더째 바꾼다 (build.sh와 같다)
rm -rf "$OUT.new"
mkdir -p "$OUT.new"
tar -xzf "$TMP/$ASSET" -C "$OUT.new"
chmod +x "$OUT.new/voxt-server" "$OUT.new"/*.sh
rm -rf "$OUT.old"
[ ! -d "$OUT" ] || mv "$OUT" "$OUT.old"
mv "$OUT.new" "$OUT"
echo "   $OUT ($("$OUT/voxt-server" --version 2>/dev/null || echo '?'))"

# 고른 모델은 서비스가 (다시) 뜨기 전에 정해 둔다: 다른 모델을 먼저 받지 않게
if [ -n "${VOXT_MODEL:-}" ]; then
  "$OUT/voxt-server" set-model "$VOXT_MODEL" || msg "모델을 정하지 못했습니다 ($VOXT_MODEL). PC 설정 창의 모델 칸에서 고르세요." "Couldn't set the model ($VOXT_MODEL). Choose one in voxt Settings on your PC."
fi

# 서비스 등록·다시 시작. 다시 실행해도 된다 (설정 파일은 그대로)
sh "$OUT/install.sh"

if [ -n "$PAIR" ]; then
  # PC가 같은 네트워크에서 이 서버를 찾아 저절로 연결한다. 서비스가 아직 안 떴어도 열어 둘 수 있다 (상태 폴더의 파일)
  echo
  msg "== Windows PC 연결" "== Connect a Windows PC"
  launchctl print "gui/$(id -u)/$LABEL" >/dev/null 2>&1 || msg "Mac에 로그인하면 서버가 시작되고, 그때 PC가 연결합니다." "The server will start when you log in to your Mac. Your PC will then connect."
  sh "$OUT/pair.sh" --accept "$PAIR" || msg "연결하지 못했습니다. PC의 voxt 설정 창에서 명령을 다시 복사해 실행하세요." "Couldn't connect. Copy the command again from voxt Settings on your PC and run it."
elif ! launchctl print "gui/$(id -u)/$LABEL" >/dev/null 2>&1; then
  echo
  msg "Mac에 로그인하면 서버가 시작됩니다. 그 뒤 'sh $OUT/pair.sh'로 페어링 코드를 받으세요." "The server will start when you log in to your Mac. Then run 'sh $OUT/pair.sh' to get a pairing code."
elif [ "$FIRST" -eq 1 ]; then
  echo
  msg "== Windows PC 연결" "== Connect a Windows PC"
  msg "voxt 설정 창 → 음성 인식 서버 → '원격 서버' → '찾기' → 이 Mac을 골라 '연결' → 아래 코드를 입력하세요." "In voxt Settings, under Speech recognition server, select Remote server → Find. Choose this Mac, select Connect, and enter the code below."
  msg "(그 화면의 명령 'pair.sh --accept …'을 새 터미널에 붙여 넣어도 됩니다)" "(You can also paste the 'pair.sh --accept …' command from that screen into a new terminal.)"
  msg "(다른 PC를 더 연결할 때: sh $OUT/pair.sh)" "(To connect another PC, run sh $OUT/pair.sh.)"
  # 서버가 상태 폴더를 만들 때까지 잠깐 기다린다. 모델을 받는 중에도 페어링은 된다
  sleep 3
  sh "$OUT/pair.sh" || msg "코드를 받지 못했습니다. 잠시 뒤 'sh $OUT/pair.sh'를 실행하세요." "Couldn't get a code. Wait a moment, then run 'sh $OUT/pair.sh'."
else
  echo
  msg "업데이트했습니다. 페어링한 PC는 그대로 연결됩니다." "Updated. Paired PCs will stay connected."
fi
