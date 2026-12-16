# 개발

소스에서 voxt를 빌드하고 고칠 때 보는 문서. 에이전트와 함께 작업할 때의 규칙(검증 원칙, 문서 고치는 법)은 [AGENTS.md](../AGENTS.md)에 있다.

## 준비

- 앱: Windows 10/11, [.NET 10 SDK](https://dotnet.microsoft.com/download). WPF라 Windows에서만 빌드된다
- 서버: [uv](https://docs.astral.sh/uv/) (Windows·macOS)

## 빌드와 실행

저장소 루트에서 (PowerShell):

```powershell
cd server
uv sync                      # 추론 서버 환경 (처음 한 번)
cd ..\app
dotnet build -c Release
.\Voxt\bin\Release\net10.0-windows\voxt.exe
```

앱이 `server/.venv`의 Python으로 서버를 띄운다. 처음 실행할 때는 모델을 내려받느라 몇 분 걸릴 수 있다.

voxt가 실행 중이면 `bin/`의 exe가 잠겨 빌드가 실패한다. 이때는 `-o <다른 폴더>`로 빌드한다.

서버만 따로 띄우는 방법과 옵션은 [server/README.md](../server/README.md), Mac 상시 서버 설치는 [server/deploy/macos/README.md](../server/deploy/macos/README.md).

## 테스트

```powershell
cd server; uv run pytest          # 서버 테스트
cd ..; dotnet test app            # 앱 테스트
```

- 앱 테스트는 서버 프로세스를 실제로 띄우므로 `server/.venv`가 있어야 한다. 모델은 곧바로 뜨는 가짜(`--model fake`)를 쓴다
- 실제 모델로 서버 시작·변환·종료를 보려면 (느림):

  ```powershell
  $env:VOXT_E2E_MODEL='2.0'; $env:VOXT_E2E_WAV='<말소리.wav>'; dotnet test app --filter ServerIntegration
  ```

- 앱과 서버를 함께 바꿀 때는 가짜 서버로 HTTP 흐름(페어링, 인증, 받아쓰기)을 먼저 돌려 본다:

  ```sh
  cd server && uv run python -m voxt_server --model fake --no-auth     # --remote도 된다
  ```

  받은 오디오의 길이·언어·방식을 문장으로 돌려준다. 앱이 띄우는 이 PC 서버를 가짜로 하려면 `settings.json`의 `server.model`을 `"fake"`로

## 폴더

| 폴더 | |
|---|---|
| `server/` | Python 추론 서버 (FastAPI, OpenAI 호환 `/v1/audio/transcriptions`). `deploy/macos/`: Mac 상시 서버 설치 |
| `app/` | C# WPF 트레이 앱 (단축키, 녹음, 오버레이, 붙여넣기, 서버 프로세스 관리) |
| `tools/` | 화면 미리보기 (`preview.cs`) |
| `docs/` | 설계와 결정 기록, 개발 문서 |
