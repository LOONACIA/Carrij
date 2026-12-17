# Mac 원격 서버 설치

Apple Silicon Mac을 모니터 없는 voxt 서버로 쓰는 방법 (설계 §4.1.1, §6.6).
Windows의 voxt는 녹음을 이 서버로 보내 텍스트를 받는다.

## 한 줄 설치

Mac의 터미널(또는 SSH)에 붙여 넣는다:

```sh
curl -fsSL https://github.com/LOONACIA/voxt/releases/latest/download/voxt-server-setup.sh | sh
```

PC의 voxt 설정 창(음성 인식 서버 → 원격 서버 → **명령 복사**)이 이 명령에 일회용 값(`VOXT_PAIR=…`)을 붙여 준다. 그 명령을 붙여 넣으면 설치가 끝난 뒤 PC가 저절로 연결된다 (코드 없음, 30분 유효).
값 없이 실행하면 최신 릴리스의 서버를 `~/voxt-server`에 받고 아래 "2. 서비스 설치"를 한 뒤, 처음이면 바로 페어링 코드를 보여 준다(→ "3. Windows 연결"의 2번부터). 비밀번호를 묻지 않고, .NET이나 저장소도 필요 없다.
같은 명령을 다시 실행하면 새 버전으로 바꾸고 서비스를 다시 띄운다. 설정·토큰·페어링한 PC·모델은 그대로다.

나머지는 직접 빌드하거나 무엇을 하는지 보고 싶을 때의 단계별 설명이다.

순서: **준비 → 서비스 설치 → Windows 연결**

## 1. 준비

처음 한 번은 화면(모니터 또는 화면 공유)이 필요하다. 이후는 SSH로 한다.

1. macOS 14 이상, Apple Silicon
2. 시스템 설정 → 일반 → 공유 → **원격 로그인(SSH)** 켜기
3. 서버 빌드(osx-arm64, .NET 런타임 포함)를 Mac의 한 폴더(기본 `~/voxt-server`)에 둔다. 서버를 돌리는 데는 .NET이나 Python이 필요 없다
   - **릴리스에서 받기**: `voxt-server-macos-arm64.tar.gz`를 받아 `~/voxt-server`에 푼다 (한 줄 설치가 하는 일)
   - **Mac에서 빌드** (.NET 10 SDK 필요. 설치: `curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 10.0`, `~/.dotnet`에 깔린다):
     ```sh
     git clone https://github.com/LOONACIA/voxt ~/Projects/voxt
     sh ~/Projects/voxt/server/deploy/macos/build.sh          # → ~/voxt-server
     ```
     돌고 있는 서버의 파일을 덮어쓰지 않도록 옆 폴더에 빌드한 뒤 폴더째 바꾼다. 업데이트도 `git pull` 뒤 같은 명령
   - Windows에서 빌드해 옮길 때:
     ```sh
     dotnet publish server/Voxt.Server -c Release -r osx-arm64 --self-contained -o out/voxt-server-osx
     scp -r out/voxt-server-osx <mac>:voxt-server
     ```
     처음 한 번의 방법이다. 이미 `~/voxt-server`가 있으면 그 안에 폴더째 들어가므로, 업데이트는 Mac에서 `build.sh`로 하거나 Mac의 폴더를 먼저 지운다
   - 이 폴더에 `voxt-server`와 라이브러리, 아래 스크립트(`install.sh`, `pair.sh`, `run-server.sh`, `uninstall.sh`)가 함께 있다

## 2. 서비스 설치

```sh
sh ~/voxt-server/install.sh
```

하는 일:
- 격리 표시(`com.apple.quarantine`) 지우기, 서버 버전 확인
- `~/.config/voxt/server.env` 만들기 (토큰 자동 생성, 권한 600). 이미 있으면 그대로 둔다
- `~/Library/LaunchAgents/com.voxt.server.plist` 등록(사용자 서비스, sudo 없음): 이 사용자가 로그인해 있는 동안 돌고(화면을 잠가도 됨), 비정상 종료면 다시 실행. 서버가 도는 동안 Mac이 잠들지 않는다 (`caffeinate`, 화면은 꺼짐)
- 예전 설치의 시스템 서비스(`/Library/LaunchDaemons/com.voxt.server.plist`)가 있으면 지운다. 이때만 `sudo` 비밀번호를 한 번 묻는다

재부팅하면 로그인해야 서버가 시작된다. FileVault를 끈 Mac이면 시스템 설정 → 사용자 및 그룹 → **자동 로그인**을 켜 두면 부팅만으로 시작된다. 정전 뒤 Mac이 저절로 켜지게 하려면(선택): `sudo pmset -a autorestart 1`

처음 시작하면 모델(약 1.7GB)을 `~/.cache/voxt/models/`로 받는다. 받는 동안 `/health`의 `download`에 진행 상황이 나온다. 끊기면 다음 시작 때 이어 받는다.

확인:

```sh
. ~/.config/voxt/server.env
curl -H "Authorization: Bearer $VOXT_TOKEN" http://127.0.0.1:8765/health
# "status":"ready", "device":"webgpu" (GPU를 못 쓰면 "cpu")
```

모델은 PC의 voxt 설정 창 모델 칸에서 바꾼다 (서버가 받아 다시 불러오고, 고른 것은 `~/.config/voxt/server.json`에 남는다). `server.env`의 `VOXT_MODEL`은 처음 값이고, 터미널에서는 `~/voxt-server/voxt-server set-model nano` 뒤 다시 시작한다. 쓰지 않는 모델은 설정 창의 고급 → "받은 모델"에서 지운다.

장치는 기본값(`auto`)이면 인코더를 GPU(WebGPU, Metal)에서, 디코더를 CPU에서 돌린다. 바꾸려면 `server.env`의 `VOXT_DEVICE`(`webgpu`, `cpu`)를 고치고 다시 시작한다 (`launchctl kickstart -k gui/$(id -u)/com.voxt.server`).

예전 Python 서버를 쓰던 Mac이면 새 폴더에서 `install.sh`를 다시 실행하면 된다. `server.env`, 서버 ID와 페어링한 기기(`~/.config/voxt/`)는 그대로 쓰므로 PC를 다시 페어링하지 않아도 된다. 예전 저장소 폴더와 Hugging Face 캐시(`~/.cache/huggingface/`)는 지워도 된다.

## 3. Windows 연결 (페어링)

서버는 같은 네트워크에 mDNS(`_voxt._tcp`)로 자신을 알린다. PC마다 한 번 페어링하면 그 PC 전용 토큰이 저장된다.

가장 쉬운 방법: PC의 voxt 설정 창 → 음성 인식 서버 → "원격 서버" → 찾은 목록에서 이 Mac을 골라 **연결** → 그 화면의 명령(`sh ~/voxt-server/pair.sh --accept …`)을 복사해 Mac에 붙여 넣는다. PC가 저절로 연결한다. 아래는 코드로 하는 방법이다 (같은 화면에 입력한다).

1. Mac에서 코드를 받는다 (SSH로 접속해서 해도 된다):
   ```sh
   sh ~/voxt-server/pair.sh
   ```
   숫자 6자리가 나오고 5분 동안 유효하다. PC가 연결되면 "연결됨: <PC 이름>"을 보여 주고 끝난다
2. Windows의 voxt 설정 창 → 받아쓰기 → **음성 인식 서버**에서 "원격 서버" → "찾기" → 목록에서 이 Mac을 골라 "연결" → 코드를 입력한다
3. 바로 연결된다. 트레이에 "준비됨 (2.0, GPU, <Mac 이름>)"이 나오면 된다

- 목록에 없으면 "주소 직접 입력"에 Mac의 LAN IP(`ipconfig getifaddr en0`, Wi-Fi만 쓰면 en1)를 적고 같은 코드로 페어링한다
- Mac의 IP가 바뀌어도 voxt가 mDNS로 같은 서버를 다시 찾아 새 주소로 붙는다. 공유기에서 IP를 고정하지 않아도 된다
- 이름(`<mac-이름>.local`)은 쓰지 않는다. 인터넷 회사 DNS가 없는 이름에 엉뚱한 공인 IP를 돌려주면 Windows가 그 답을 먼저 써서 접속이 안 된다
- 이전처럼 `settings.json`의 `server.url`·`server.token`에 `server.env`의 `VOXT_TOKEN`을 직접 적어도 동작한다

로그(`%LOCALAPPDATA%\voxt\logs\voxt.log`)의 "변환 완료" 줄에서 왕복 − 처리 시간이 네트워크 부담이다.

## 운영

| 할 일 | 명령 |
|---|---|
| 로그 | `tail -f ~/Library/Logs/voxt-server.log` (받아쓴 내용은 남기지 않음) |
| 다시 시작 | `launchctl kickstart -k gui/$(id -u)/com.voxt.server` |
| 상태 | `launchctl print gui/$(id -u)/com.voxt.server \| head -20` |
| 멈추기 | `launchctl bootout gui/$(id -u)/com.voxt.server` (다시 로그인하면 켜짐). 서버 프로세스를 `kill`(SIGTERM)해도 다시 띄워지지 않는다 |
| 다시 켜기 | `launchctl bootstrap gui/$(id -u) ~/Library/LaunchAgents/com.voxt.server.plist` |
| 업데이트 | PC의 voxt 설정 창 맨 위에 알림이 뜨면 **서버 업데이트**를 누른다 (launchd 서비스로 도는 서버만). 또는 한 줄 설치 명령을 다시 실행. LaunchAgent가 바뀐 릴리스는 한 줄 설치 명령으로. 저장소에서 빌드하면 `git -C ~/Projects/voxt pull && sh ~/Projects/voxt/server/deploy/macos/build.sh` (돌고 있으면 새 빌드로 다시 띄움) |
| 페어링한 기기 목록 | `sh ~/voxt-server/pair.sh --list` |
| 기기 연결 끊기 | `sh ~/voxt-server/pair.sh --remove <PC 이름>` (재시작 없이 바로 반영) |
| 제거 | `sh ~/voxt-server/uninstall.sh` (설정 파일·모델은 남김) |

## 주의

- **평문 HTTP**다. 집 LAN 안에서만 쓰고, 공유기 포트 포워딩으로 밖에 열지 않는다. 페어링하는 순간 같은 네트워크에서 엿보면 코드를 가로챌 수 있으니 믿을 수 있는 네트워크에서 페어링한다
- mDNS 광고는 Mac의 mDNSResponder에 `dns-sd`로 맡긴다 (`ps aux | grep dns-sd`로 확인)
- **FileVault**가 켜져 있으면 재부팅 뒤 누군가 로그인하기 전까지 디스크가 잠겨 서버가 시작되지 않는다 (자동 로그인도 쓸 수 없다). 정전 뒤 자동 복구가 중요하면 이 점을 고려한다
- macOS **방화벽**을 켜 두었다면 화면 없이 허용 창을 누를 수 없으니 미리 허용한다:
  `sudo /usr/libexec/ApplicationFirewall/socketfilterfw --add ~/voxt-server/voxt-server`
- 서비스에서도 GPU(WebGPU)를 쓴다. 설치 후 `/health`의 `device`가 `webgpu`가 아니면 CPU로 돌고 있는 것 (로그에 이유가 남는다)
