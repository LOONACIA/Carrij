# 개발

소스에서 voxt를 빌드하고 고칠 때 보는 문서. 에이전트와 함께 작업할 때의 규칙(검증 원칙, 문서 고치는 법)은 [AGENTS.md](../AGENTS.md)에 있다.

## 준비

- [.NET 10 SDK](https://dotnet.microsoft.com/download). 앱 화면(`app/Voxt`)은 WPF라 Windows에서 실행된다. 로직(`app/Voxt.Core`)과 설정 창 ViewModel(`app/Voxt.Presentation`), 그 테스트(`app/Voxt.Core.Tests`)는 macOS에서도 빌드·실행된다. 서버(`server/VoxtServer`)는 Windows·macOS에서 빌드된다
- macOS에서 Windows 프로젝트는 `-p:EnableWindowsTargeting=true`로 컴파일만 된다 (예: `dotnet build app/Voxt.Tests -p:EnableWindowsTargeting=true`). WPF 화면의 실행과 확인은 Windows에서
- macOS 앱(`app/Voxt.Ui` Avalonia 화면, `app/Voxt.Mac` macOS 구현)은 macOS에서 빌드·실행한다. 서버 감시 프로그램(`voxt-watch`)을 clang으로 빌드하므로 Xcode 명령줄 도구(`xcode-select --install`)가 필요하다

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

macOS 앱 (macOS에서):

```sh
sh tools/mac-app.sh            # out/mac/voxt.app (서버·서버 감시 프로그램 포함, 이 컴퓨터용 서명)
open out/mac/voxt.app          # 메뉴 막대에 아이콘이 생긴다
```

- .NET 10 런타임이 있어야 실행된다 (런타임을 넣은 배포 묶음은 아직 없음)
- 데이터는 `~/Library/Application Support/voxt`, 로그는 `~/Library/Logs/voxt`
- 단축키와 붙여넣기에는 손쉬운 사용 권한, 녹음에는 마이크 권한이 필요하다. 번들을 다시 만들면 서명이 바뀌어 macOS가 권한을 다시 물을 수 있다 (시스템 설정에서 voxt를 지우고 다시 허용)

Avalonia Windows 앱 (WPF 앱을 대신할 것, Windows에서):

```powershell
dotnet build app/Voxt.WinApp -c Release
.\app\Voxt.WinApp\bin\Release\net10.0-windows\voxt-next.exe
```

WPF 앱과 데이터 폴더·단일 실행 이름을 같이 쓰므로 하나만 뜬다 (WPF 앱을 끄고 실행).

## 테스트

```powershell
dotnet test app                   # 앱과 서버 테스트 (app/voxt.slnx에 서버 프로젝트도 있다)
dotnet test app/Voxt.Core.Tests   # 로직·ViewModel 테스트만 (macOS에서도)
dotnet test app/Voxt.Mac.Tests    # macOS 구현: 서버 프로세스 트리 정리, 보조키 판정 (macOS에서)
```

- Windows 앱 테스트(`Voxt.Tests`)는 서버 프로세스를 실제로 띄운다. 모델은 곧바로 뜨는 가짜(`--model fake`)를 쓴다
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

화면 미리보기 (사용자 화면에 창을 띄우지 않는다):

```sh
dotnet run tools/preview.cs -- <출력 폴더> [장면...]                    # WPF (Windows)
dotnet run tools/preview-ui.cs -- <출력 폴더> [--os mac|windows] [장면...]  # Avalonia (macOS·Windows)
```

## 릴리스 파일

```powershell
pwsh tools/release.ps1
```

앱과 서버 csproj의 `<Version>`이 같아야 한다 (다르면 멈춤. 새 버전이면 두 곳을 먼저 고친다). `out/release/dist`에 Windows 설치 파일(`voxt-app-win-Setup.exe`, Velopack), 설치 없이 쓰는 zip, 업데이트용 파일(`releases.win.json`, `*.nupkg`), Mac 서버 묶음과 한 줄 설치 스크립트가 생긴다. 무엇이 들어 있어야 하는지 확인하고, 빠지면 멈춘다. Velopack의 `vpk`는 `dotnet-tools.json`에 있어 스크립트가 복원한다.

올리기는 손으로: `gh release create v<버전> out/release/dist/* --title "voxt <버전>"`. 앱의 업데이트 확인과 Mac 한 줄 설치가 "최신 릴리스"를 보므로, 시험용이면 `--prerelease`나 `--draft`로 올린다.

설치 파일로 설치한 voxt는 `%LOCALAPPDATA%\voxt-app`에 있고, 데이터(`%LOCALAPPDATA%\voxt`)는 소스에서 빌드한 voxt와 같이 쓴다. 둘을 함께 실행할 수는 없다 (하나만 뜸).

## 폴더

| 폴더 | |
|---|---|
| `server/` | 추론 서버 (`VoxtServer/`: C#, ONNX Runtime, OpenAI 호환 `/v1/audio/transcriptions`, `VoxtServer.Tests/`). `deploy/macos/`: Mac 상시 서버 설치 (`setup.sh`는 릴리스의 한 줄 설치) |
| `app/` | 트레이(메뉴 막대) 앱. `Voxt.Core`: 운영체제와 무관한 로직(설정, 단축키 상태 머신, 받아쓰기 흐름, 서버 관리, 업데이트)과 포트. `Voxt.Presentation`: 설정 창 ViewModel. `Voxt`: WPF 화면·트레이·조립. `Voxt.Windows`: Windows 구현(키보드 훅, 녹음, 붙여넣기, 서버 프로세스). `Voxt.Ui`: Avalonia 공용 화면. `Voxt.Mac`: macOS 구현. `Voxt.MacApp`: macOS 앱 조립·메뉴 막대. `Voxt.Core.Tests`·`Voxt.Tests`·`Voxt.Mac.Tests`: 테스트 |
| `tools/` | 화면 미리보기 (`preview.cs`: WPF, `preview-ui.cs`: Avalonia), 릴리스 파일 만들기 (`release.ps1`), Mac 앱 번들 (`mac-app.sh`) |
| `docs/` | 설계와 결정 기록, 개발 문서 |
