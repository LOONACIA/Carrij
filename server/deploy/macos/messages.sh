#!/bin/sh
# setup.sh는 설치 파일을 받기 전에도 실행되므로 같은 판정을 직접 한다.
case ${VOXT_LANG:-${LC_ALL:-${LC_MESSAGES:-${LANG:-}}}} in
  [kK][oO]*) VOXT_LANG=ko ;;
  *) VOXT_LANG=en ;;
esac
export VOXT_LANG

msg() {
  if [ "$VOXT_LANG" = ko ]; then printf '%s\n' "$1"; else printf '%s\n' "$2"; fi
}
