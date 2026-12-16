# voxt-server

voxt의 로컬 음성 인식 서버. Cohere Transcribe 2 (`cohere-transcribe-2.0` / `2.0-nano`)를 transformers로 실행한다.
평소에는 voxt 앱이 자식 프로세스로 실행하므로 직접 띄울 일은 없다.

## 설치

```powershell
cd server
uv sync
```

- Python 3.12. PyTorch는 Windows·Linux에서 CUDA 13.2 빌드(GPU 없는 PC에서도 CPU로 동작), macOS(Apple Silicon)에서 PyPI 빌드(MPS)
- transformers는 Cohere Transcribe 2 지원이 정식 릴리스에 들어갈 때까지 main 브랜치 커밋으로 고정
- 모델은 첫 실행 때 Hugging Face에서 받는다 (2.0 약 4GB, nano 약 1GB). 이후에는 캐시에서 바로 읽는다

## 직접 실행 (테스트용)

```powershell
cd server
.venv\Scripts\python.exe -m voxt_server --model nano --device cpu --no-auth
# stdout 첫 줄: VOXT_LISTENING port=54321
curl.exe -F file=@..\spike\samples\negation.wav -F model=voxt http://127.0.0.1:54321/v1/audio/transcriptions
```

| 옵션 | 기본값 | |
|---|---|---|
| `--model` | `2.0` | `2.0`, `nano` 또는 Hugging Face 모델 ID |
| `--device` | `auto` | `auto`(CUDA → MPS → CPU 순), `cuda`, `mps`, `cpu`. MPS가 지원하지 않는 연산은 CPU로 처리 |
| `--dtype` | `auto` | `auto`, `bfloat16`, `float16`, `float32` |
| `--threads` | | CPU 추론 스레드 수 |
| `--port` | `0` | 0이면 OS가 빈 포트를 고르고 stdout 첫 줄로 알린다 |
| `--no-auth` | | 토큰 확인을 끈다. 없으면 `VOXT_TOKEN` 환경 변수가 필요 |

## 원격 서버로 실행

다른 PC의 voxt가 접속하는 상시 서버 (설계 §4.1.1). 고정 포트와 고정 토큰으로 띄운다.

```powershell
cd server
$env:VOXT_TOKEN = "<긴 무작위 문자열>"
.venv\Scripts\python.exe -m voxt_server --model 2.0 --host 0.0.0.0 --port 8765
```

- Windows에서 다른 PC가 접속하려면 방화벽 규칙이 필요하다 (관리자 PowerShell, 개인 네트워크만):
  `New-NetFirewallRule -DisplayName "voxt server" -Direction Inbound -Protocol TCP -LocalPort 8765 -Profile Private -Action Allow`
- 접속하는 쪽 `settings.json`:
  ```json
  "server": { "url": "http://<서버 주소>:8765", "token": "<같은 토큰>", ... }
  ```
- 평문 HTTP다. 집 LAN이나 Tailscale 안에서만 쓰고, 공유기 포트 포워딩으로 밖에 열지 않는다
- **Mac에 상시 서버로 설치**: [`deploy/macos/README.md`](deploy/macos/README.md) (launchd 서비스, 측정, Tailscale)

## API

모든 요청에 `Authorization: Bearer <VOXT_TOKEN>`이 필요하다 (`--no-auth` 제외).

- `GET /health` → `{"status": "loading" | "ready" | "error", "model", "device", "dtype", "load_s", "error", "version"}`
- `POST /v1/audio/transcriptions` (OpenAI 호환 multipart)
  - `file`: WAV·FLAC·OGG 등. 다채널은 mono로, 16kHz가 아니면 리샘플링
  - `model`: 호환용 (무시하고 로딩된 모델을 씀)
  - 확장: `language`(`auto` 또는 `ko`·`en` 등 14개 언어), `transcript_mode`(`clean`·`verbatim`)
  - `response_format`: `json`(기본), `verbose_json`, `text`
  - 응답: `{"text", "duration", "language", "transcript_mode", "model", "processing_ms"}`
- 요청은 16MB까지 (5분 16kHz mono WAV는 약 9.6MB). 본문은 디스크에 쓰지 않고 메모리에서만 처리하며, 받아쓴 내용은 로그에 남기지 않는다

## 테스트

```powershell
cd server
.venv\Scripts\python.exe -m pytest
```

모델 없이 가짜 엔진으로 API(인증, 크기 제한, 메모리 처리, 리샘플링, 오류 형식)를 검사한다.
