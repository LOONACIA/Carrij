# Mac 원격 서버 설치

Apple Silicon Mac을 모니터 없는 voxt 서버로 쓰는 방법 (설계 §4.1.1, §6.6).
Windows의 voxt는 녹음을 이 서버로 보내 텍스트를 받는다.

순서: **준비 → 측정(장치 고르기) → 서비스 설치 → Windows 연결**

## 1. 준비

처음 한 번은 화면(모니터 또는 화면 공유)이 필요하다. 이후는 SSH로 한다.

1. macOS 14 이상, Apple Silicon
2. 시스템 설정 → 일반 → 공유 → **원격 로그인(SSH)** 켜기
3. 개발 도구와 uv
   ```sh
   xcode-select --install                              # git
   curl -LsSf https://astral.sh/uv/install.sh | sh     # uv
   ```
4. **Tailscale** (로그인 전에도 동작하도록 시스템 데몬으로)
   ```sh
   brew install tailscale
   sudo tailscaled install-system-daemon
   sudo tailscale up                                   # 나오는 주소로 로그인
   tailscale status                                    # 이 Mac의 이름(MagicDNS) 확인
   ```
   Windows PC들에도 Tailscale을 설치하고 같은 계정으로 로그인한다
5. 저장소 받기 (비공개 저장소라 GitHub 로그인 필요: `brew install gh && gh auth login`)
   ```sh
   gh repo clone <계정>/voxt ~/voxt
   cd ~/voxt/server && uv sync --locked                # macOS에서는 PyPI torch(MPS 포함)를 받는다
   ```

## 2. 측정: MPS와 CPU 중 고르기

녹음 샘플과 데스크톱 CUDA 기준 결과는 git에 없으니 데스크톱에서 복사한다 (Windows PowerShell, voxt 폴더에서):

```powershell
scp -r spike\samples <mac-이름>:voxt/spike/
scp spike\results\<2.0-cuda-...json 파일> <mac-이름>:voxt/spike/results/
```

Mac에서:

```sh
cd ~/voxt && sh spike/mac_benchmark.sh
```

- 처음에는 모델(약 4GB)을 받는다
- MPS bfloat16·float16·float32, CPU float32를 차례로 재고, 마지막에 데스크톱 결과와 비교한 표를 보여 준다 (`spike/results/compare-*.md`)
- 고르는 기준: **기준과 다른 결과가 적고**(특히 부정어·숫자의 "필수 표현"), 그중 **10초 이하 클립 지연이 가장 짧은** 조합
- MPS가 실패하면(지원하지 않는 연산 등) 그 조합만 실패로 표시하고 다음으로 넘어간다

## 3. 서비스 설치

```sh
cd ~/voxt && sh server/deploy/macos/install.sh
```

하는 일:
- `uv sync --locked`
- `~/.config/voxt/server.env` 만들기 (토큰 자동 생성, 권한 600). 이미 있으면 그대로 둔다
- `/Library/LaunchDaemons/com.voxt.server.plist` 등록: 로그인하지 않아도 부팅 때 시작, 비정상 종료면 다시 실행
- 잠자기 끄기, 정전 후 자동 켜짐 (`pmset`)

측정에서 고른 장치를 `server.env`에 적고 다시 시작한다:

```sh
nano ~/.config/voxt/server.env          # VOXT_DEVICE=mps, VOXT_DTYPE=float16 처럼
sudo launchctl kickstart -k system/com.voxt.server
```

확인:

```sh
. ~/.config/voxt/server.env
curl -H "Authorization: Bearer $VOXT_TOKEN" http://127.0.0.1:8765/health
# "status":"ready", "device":"mps:0" (또는 cpu)
```

## 4. Windows 연결

각 PC의 `%LOCALAPPDATA%\voxt\settings.json`:

```json
"server": {
  "url": "http://<mac-이름>:8765",
  "token": "<server.env의 VOXT_TOKEN>",
  ...
}
```

트레이에 "대기 중 (2.0, GPU, 외부 서버)"가 나오면 된다. 로그(`%LOCALAPPDATA%\voxt\logs\voxt.log`)의 "변환 완료" 줄에서 왕복 − 처리 시간이 네트워크 부담이다.

## 운영

| 할 일 | 명령 |
|---|---|
| 로그 | `tail -f ~/Library/Logs/voxt-server.log` (받아쓴 내용은 남기지 않음) |
| 다시 시작 | `sudo launchctl kickstart -k system/com.voxt.server` |
| 상태 | `sudo launchctl print system/com.voxt.server \| head -20` |
| 업데이트 | `cd ~/voxt && git pull && (cd server && uv sync --locked) && sudo launchctl kickstart -k system/com.voxt.server` |
| 제거 | `sh server/deploy/macos/uninstall.sh` (설정 파일·모델 캐시는 남김) |

## 주의

- **평문 HTTP**다. Tailscale이나 집 LAN 안에서만 쓰고, 공유기 포트 포워딩으로 밖에 열지 않는다
- **FileVault**가 켜져 있으면 재부팅 뒤 누군가 잠금을 풀기 전까지 디스크가 잠겨 서버가 시작되지 않는다. 정전 뒤 자동 복구가 중요하면 이 점을 고려한다
- macOS **방화벽**을 켜 두었다면 화면 없이 허용 창을 누를 수 없으니 미리 허용한다:
  `sudo /usr/libexec/ApplicationFirewall/socketfilterfw --add ~/voxt/server/.venv/bin/python`
  (`.venv/bin/python`이 실제 Python을 가리키는 링크라면 `realpath`로 나온 경로도 함께)
- 로그인 없이 도는 서비스(LaunchDaemon)에서도 MPS를 쓸 수 있는지는 설치 후 `/health`의 `device`로 확인한다. `mps`가 아니면 측정 때와 달리 CPU로 돌고 있는 것
