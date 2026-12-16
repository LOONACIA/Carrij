#!/bin/sh
# launchd 서비스를 내리고 지운다. 설정·기기 목록(~/.config/voxt/)과 모델(~/.cache/voxt/models/)은 남긴다.
set -eu
LABEL="com.voxt.server"
launchctl bootout "gui/$(id -u)/$LABEL" 2>/dev/null || true
rm -f "$HOME/Library/LaunchAgents/$LABEL.plist"
# 예전 설치(시스템 서비스)가 남아 있으면 그것도 (sudo)
if [ -f "/Library/LaunchDaemons/$LABEL.plist" ]; then
  sudo launchctl bootout "system/$LABEL" 2>/dev/null || true
  sudo rm -f "/Library/LaunchDaemons/$LABEL.plist"
  echo "예전 설치가 끈 잠자기는 그대로입니다 (되돌리기: sudo pmset -a sleep 1)."
fi
echo "서비스를 지웠습니다."
echo "모델까지 지우려면: rm -rf ~/.cache/voxt/models"
