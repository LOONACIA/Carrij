#!/bin/sh
# setup.sh는 설치 파일을 받기 전에도 실행되므로 같은 판정을 직접 한다.
language=${CARRIJ_LANG:-${LC_ALL:-${LC_MESSAGES:-${LANG:-}}}}
if [ -z "$language" ] && [ "$(uname 2>/dev/null || :)" = Darwin ]; then
  language=$(defaults read -g AppleLanguages 2>/dev/null | awk -F '[^a-zA-Z]+' '{for (i=1;i<=NF;i++) if ($i != "") {print $i; exit}}' || :)
  if [ -z "$language" ]; then language=$(defaults read -g AppleLocale 2>/dev/null || :); fi
fi
case $language in
  [kK][oO]*) CARRIJ_LANG=ko ;;
  *) CARRIJ_LANG=en ;;
esac
export CARRIJ_LANG

msg() {
  if [ "$CARRIJ_LANG" = ko ]; then printf '%s\n' "$1"; else printf '%s\n' "$2"; fi
}
