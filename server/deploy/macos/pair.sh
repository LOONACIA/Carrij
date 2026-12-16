#!/bin/sh
# voxt 원격 서버에 Windows PC를 페어링하는 코드를 보여 준다 (설계 §6.7). 서버가 실행 중이어야 한다.
#   sh pair.sh              코드 받기 (5분 유효, 연결되면 끝남)
#   sh pair.sh --list       페어링한 기기 목록
#   sh pair.sh --remove 이름  그 기기의 연결 끊기
set -eu
SERVER_DIR="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$SERVER_DIR"  # voxt_server는 설치된 패키지가 아니라 이 폴더에서 찾는다 (uv package = false)
exec "$SERVER_DIR/.venv/bin/python" -m voxt_server pair "$@"
