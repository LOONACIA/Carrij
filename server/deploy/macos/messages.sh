#!/bin/sh
# setup.sh는 설치 파일을 받기 전에도 실행되므로 같은 판정을 직접 한다.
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
