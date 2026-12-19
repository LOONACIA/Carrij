#!/bin/sh
# Carrij 원격 서버에 Windows PC를 페어링하는 코드를 보여 준다 (설계 §6.7). 서버가 실행 중이어야 한다.
#   sh pair.sh              코드 받기 (5분 유효, 연결되면 끝남)
#   sh pair.sh --accept 값   PC의 Carrij가 복사해 준 명령으로 연결 (PC가 저절로 연결, 30분 유효)
#   sh pair.sh --list       페어링한 기기 목록
#   sh pair.sh --remove 이름  그 기기의 연결 끊기
set -eu
. "$(dirname "$0")/messages.sh"
exec "$(cd "$(dirname "$0")" && pwd)/carrij-server" pair "$@"
