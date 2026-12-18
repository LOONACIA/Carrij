#!/bin/sh
# launchd 서비스를 내리고 지운다. 설정·기기 목록(~/.config/voxt/)과 모델(~/.cache/voxt/models/)은 남긴다.
set -eu
. "$(dirname "$0")/messages.sh"
LABEL="com.voxt.server"
launchctl bootout "gui/$(id -u)/$LABEL" 2>/dev/null || true
rm -f "$HOME/Library/LaunchAgents/$LABEL.plist"
msg "서비스를 지웠습니다." "Service removed."
msg "모델까지 지우려면: rm -rf ~/.cache/voxt/models" "To delete the models too, run rm -rf ~/.cache/voxt/models"
