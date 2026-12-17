# voxt-server

voxt의 음성 인식 서버. Cohere Transcribe 2 (`cohere-transcribe-2.0` / `2.0-nano`)의 ONNX 변환본을 ONNX Runtime으로 돌리는 C# 프로그램이다 (`Voxt.Server/`, 설계 `docs/DESIGN.md` §4.1).
평소에는 voxt 앱이 자식 프로세스로 실행하므로 직접 띄울 일은 없다. 앱을 빌드하면 출력 폴더의 `server\`에 함께 빌드된다.

- 모델은 첫 실행 때 Hugging Face의 [onnx-community](https://huggingface.co/onnx-community/cohere-transcribe-2.0-ONNX) 변환본을 받는다 (2.0: CPU 약 2.3GB, GPU 약 1.7GB / nano: 약 0.5GB). 리비전과 해시를 고정해 확인하고, 끊기면 다음 실행 때 이어 받는다
  - 위치: Windows `%LOCALAPPDATA%\voxt\models`, Mac·Linux `~/.cache/voxt/models` (`--models-dir`로 바꿈)
  - 4비트 행렬곱을 int8로 계산하도록(`accuracy_level` 4) 그래프 파일만 고쳐 옆에 둔다 (`*.a4.onnx`)
- 실행 장치: 인코더는 WebGPU(Mac Metal) 또는 CPU, 디코더는 늘 CPU. Windows는 기본이 CPU

## 직접 실행 (테스트용)

```powershell
dotnet run --project server/Voxt.Server -c Release -- --model nano --no-auth
# stdout 첫 줄: VOXT_LISTENING port=54321
curl.exe -F file=@<녹음.wav> -F model=voxt http://127.0.0.1:54321/v1/audio/transcriptions
```

| 옵션 | 기본값 | |
|---|---|---|
| `--model` | `2.0` | `2.0`, `nano` 또는 `onnx/`와 `tokenizer.json`이 있는 변환본 폴더. `fake`: 모델 없이 곧바로 뜨는 가짜 엔진 (확인용) |
| `--device` | `auto` | 인코더를 돌릴 곳. `auto`(Mac은 WebGPU, 그 밖은 CPU), `webgpu`, `cpu`. 예전 값 `cuda`·`mps`는 `auto`로 본다 |
| `--threads` | 코어 수 (최대 8) | CPU 추론 스레드 수 |
| `--port` | `0` | 0이면 OS가 빈 포트를 고르고 stdout 첫 줄로 알린다 (`--remote`면 8765) |
| `--host` | `127.0.0.1` | `--remote`면 `0.0.0.0` |
| `--remote` | | 원격 서버: mDNS로 LAN에 알리고, 페어링한 기기의 토큰을 받는다 (`VOXT_TOKEN`은 선택) |
| `--hosted` | | voxt 앱이 띄운 원격 서버 (Windows의 "같은 네트워크에 공유"). mDNS TXT에 `host=app`, 업데이트 요청은 stdout `VOXT_UPDATE_REQUESTED name=…`으로 앱에 알리기만 한다 |
| `--name` | 컴퓨터 이름 | `--remote`에서 같은 네트워크에 보일 이름 |
| `--state-dir` | Mac·Linux `~/.config/voxt`, Windows `%LOCALAPPDATA%\voxt\server` | 서버 ID·페어링한 기기 목록 |
| `--models-dir` | 위 모델 위치 | 모델 파일을 받아 둘 폴더 |
| `--max-body-mb` | `16` | 요청 크기 제한 |
| `--no-auth` | | 토큰 확인을 끈다. 없으면 `VOXT_TOKEN` 환경 변수가 필요 (`--remote`는 없어도 됨) |
| `--version`, `--help` | | 버전, 옵션 목록 |

`voxt-server model-status [--model] [--device] [--models-dir]`는 서버를 띄우지 않고 모델을 다 받아 두었는지와 더 받을 바이트를 JSON 한 줄로 알린다 (`{"model":"2.0","ready":false,"download_bytes":2290000000}`). 앱이 처음 실행에 받을지 물을 때 쓴다.

`--dtype`은 예전 Python 서버와의 호환으로 받기만 한다. 로그는 stderr로 나오고, 받아쓴 내용은 남기지 않는다. `HF_ENDPOINT`로 Hugging Face 미러를 쓸 수 있다.

## 원격 서버로 실행

다른 PC의 voxt가 접속하는 상시 서버 (설계 §4.1.1, §6.7). 같은 네트워크에 mDNS로 자신을 알리고(Mac `dns-sd`, Windows `DnsServiceRegister`), PC는 페어링 코드로 연결한다.

```powershell
voxt-server --remote --model 2.0
# 다른 터미널에서: PC를 페어링하는 코드 (5분 유효)
voxt-server pair
```

- 접속하는 PC: voxt 설정 창 → 받아쓰기 → 음성 인식 서버에서 "원격 서버" → "찾기" → 목록에서 서버를 골라 "연결" → 코드 입력
- `pair --accept <비밀값>`: PC의 voxt가 복사해 준 명령에 든 값으로 페어링을 연다 (30분, 영문·숫자 16자 이상). PC가 같은 네트워크에서 찾아 저절로 연결한다
- 모델: PC의 설정 창 모델 칸이 `POST /v1/model`로 바꾼다 (고른 것은 상태 폴더의 `server.json`에 남아 다음 시작에 `--model`보다 앞선다). `voxt-server set-model <모델>`도 같다. 받은 모델 목록·지우기는 `GET /v1/models`, `DELETE /v1/models/{모델}`, 이 PC에서는 `voxt-server model-delete <모델>`
- PC의 설정 창 "연결 끊기"는 `DELETE /v1/pair`로 그 PC의 페어링만 지운다
- `pair --list`로 페어링한 기기 목록, `pair --remove <이름>`으로 연결 끊기 (서버 재시작 없이 반영)
- `pair --open`은 코드를 열고 기다리지 않고 끝난다. `--json`을 붙이면 `--open`은 `{"code", "expires"}`, `--list`는 `{"devices": [...]}`를 한 줄로 (Windows 앱이 설정 창에 코드와 연결한 PC를 보일 때)
- **Windows PC를 서버로**: 그 PC의 voxt 설정 창에서 "같은 네트워크에 공유"를 켠다. 앱이 띄우는 서버를 원격 서버로 열고 방화벽 규칙을 더한다(관리자 확인 한 번). 다른 PC는 그 설정 창의 "PC 연결" 코드로 연결한다
- Linux에서는 mDNS로 알리지 않는다. PC에서 "주소 직접 입력"을 쓴다
- Windows에서 손으로 띄운 서버에 다른 PC가 접속하려면 방화벽 규칙이 필요하다 (관리자 PowerShell, 개인 네트워크만. 앱의 공유는 이것을 대신 한다):
  `New-NetFirewallRule -DisplayName "voxt server" -Direction Inbound -Protocol TCP -LocalPort 8765 -Profile Private -Action Allow`
- 페어링 대신 고정 토큰을 쓰려면 서버에 `VOXT_TOKEN`을 주고, 접속하는 쪽 `settings.json`에 적는다:
  ```json
  "server": { "url": "http://<서버 주소>:8765", "token": "<같은 토큰>", ... }
  ```
- 평문 HTTP다. 집 LAN 안에서만 쓰고, 공유기 포트 포워딩으로 밖에 열지 않는다
- **Mac에 상시 서버로 설치**: [`deploy/macos/README.md`](deploy/macos/README.md) (launchd 서비스)

## API

모든 요청에 `Authorization: Bearer <토큰>`이 필요하다 (`--no-auth` 제외). 토큰은 `VOXT_TOKEN`, 또는 `--remote`에서 페어링으로 받은 기기 토큰.

- `POST /v1/pair` (`--remote`만, 토큰 없이) `{"code": "123456", "device_name": "...", "previous_device_id": "..."}` → `{"token", "device_id", "server_id", "server_name"}`. 코드는 한 번만 쓰이고, 5번 틀리면 폐기
- `GET /health` → `{"status": "loading" | "ready" | "error", "model", "device", "dtype", "load_s", "error", "version"}`
  - 모델 파일을 받는 중이면 `"download": {"done", "total"}` (바이트)
  - `--remote`면 `server_id`, `server_name`, `update`(`self`: launchd Mac 서버, `app`: 앱이 공유하는 서버, `manual`)도
- `POST /v1/update` (`--remote`만): Mac 서비스는 최신 릴리스로 스스로 업데이트(202 `updating`), `--hosted`는 앱에 알리기만(202 `notified`), 그 밖은 501
- `POST /v1/audio/transcriptions` (OpenAI 호환 multipart)
  - `file`: WAV (PCM 8·16·24·32비트, float). 다채널은 mono로, 16kHz가 아니면 다시 표본화
  - `model`: 호환용 (무시하고 로딩된 모델을 씀)
  - 확장: `language`(`auto` 또는 `ko`·`en` 등 14개 언어), `transcript_mode`(`clean`·`verbatim`)
  - `response_format`: `json`(기본), `verbose_json`, `text`
  - 응답: `{"text", "duration", "language", "transcript_mode", "model", "processing_ms"}`
- 요청은 16MB까지 (5분 16kHz mono WAV는 약 9.6MB). 본문은 디스크에 쓰지 않고 메모리에서만 처리한다
- 오류는 `{"error": {"message", "type", "code"}}`

## 테스트

```powershell
dotnet test server/Voxt.Server.Tests
```

모델 없이 실제 HTTP 서버를 띄워 인증(실행별 토큰, 기기 토큰), 페어링 코드(만료, 한 번만, 틀린 횟수), 상태 파일, 크기 제한, WAV 변환, mDNS 주소 고르기를 검사한다.
