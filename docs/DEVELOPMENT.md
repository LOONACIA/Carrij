# 개발

소스에서 voxt를 빌드하고 고칠 때 보는 문서. 에이전트와 함께 작업할 때의 규칙(검증 원칙, 문서 고치는 법)은 [AGENTS.md](../AGENTS.md)에 있다.

## 준비

- [.NET 10 SDK](https://dotnet.microsoft.com/download). 앱은 WPF라 Windows에서만 빌드된다. 서버(`server/VoxtServer`)는 Windows·macOS에서 빌드된다

## 빌드와 실행

저장소 루트에서 (PowerShell):

```powershell
cd app
dotnet build -c Release
.\Voxt\bin\Release\net10.0-windows\voxt.exe
```

앱을 빌드하면 추론 서버도 함께 빌드돼 출력 폴더의 `server\voxt-server.exe`에 놓이고, 앱이 그것을 띄운다. 처음 실행할 때는 모델(약 2.3GB)을 `%LOCALAPPDATA%\voxt\models`로 내려받느라 몇 분 걸릴 수 있다.

voxt가 실행 중이면 `bin/`의 exe가 잠겨 빌드가 실패한다. 이때는 프로젝트를 지정해 다른 폴더로 빌드한다: `dotnet build Voxt -c Release -o <다른 폴더>` (솔루션 전체에 `-o`를 주면 프로젝트끼리 출력이 겹친다)

서버만 따로 띄우는 방법과 옵션은 [server/README.md](../server/README.md), Mac 상시 서버 설치는 [server/deploy/macos/README.md](../server/deploy/macos/README.md).

## 테스트

```powershell
dotnet test app                   # 앱과 서버 테스트 (app/voxt.slnx에 서버 프로젝트도 있다)
```

- 앱 테스트는 서버 프로세스를 실제로 띄운다. 모델은 곧바로 뜨는 가짜(`--model fake`)를 쓴다
- 실제 모델로 서버 시작·변환·종료를 보려면 (느림):

  ```powershell
  $env:VOXT_E2E_MODEL='2.0'; $env:VOXT_E2E_WAV='<말소리.wav>'; dotnet test app --filter ServerIntegration
  ```

- 앱과 서버를 함께 바꿀 때는 가짜 서버로 HTTP 흐름(페어링, 인증, 받아쓰기)을 먼저 돌려 본다:

  ```sh
  dotnet run --project server/VoxtServer -- --model fake --no-auth     # 받아쓰기만 (토큰 없이)
  dotnet run --project server/VoxtServer -- --model fake --remote      # 페어링·기기 토큰 (포트 8765, mDNS로 알림)
  dotnet run --project server/VoxtServer -- pair                       # 다른 터미널에서: 페어링 코드
  ```

  받은 오디오의 길이·언어·방식을 문장으로 돌려준다. 앱이 띄우는 이 PC 서버를 가짜로 하려면 `settings.json`의 `server.model`을 `"fake"`로

## 폴더

| 폴더 | |
|---|---|
| `server/` | 추론 서버 (`VoxtServer/`: C#, ONNX Runtime, OpenAI 호환 `/v1/audio/transcriptions`, `VoxtServer.Tests/`). `deploy/macos/`: Mac 상시 서버 설치 |
| `app/` | C# WPF 트레이 앱 (단축키, 녹음, 오버레이, 붙여넣기, 서버 프로세스 관리) |
| `tools/` | 화면 미리보기 (`preview.cs`) |
| `docs/` | 설계와 결정 기록, 개발 문서 |
