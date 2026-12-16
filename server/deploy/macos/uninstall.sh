#!/bin/sh
# launchd 서비스를 내리고 지운다. 설정 파일(~/.config/voxt/server.env)과 모델 캐시는 남긴다.
set -eu
LABEL="com.voxt.server"
sudo launchctl bootout "system/$LABEL" 2>/dev/null || true
sudo rm -f "/Library/LaunchDaemons/$LABEL.plist"
echo "서비스를 지웠습니다. 잠자기 설정은 그대로입니다 (되돌리기: sudo pmset -a sleep 1)."
