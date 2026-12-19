# 개발

소스에서 Carrij를 빌드하고 고칠 때 보는 문서. 에이전트와 함께 작업할 때의 규칙(검증 원칙, 문서 고치는 법)은 [AGENTS.md](../AGENTS.md)에 있다.

## 준비

- [.NET 10 SDK](https://dotnet.microsoft.com/download). Windows 앱(`app/Carrij.WinApp`)은 Windows에서 실행된다. 로직(`app/Carrij.Core`)과 설정 창 ViewModel(`app/Carrij.Presentation`), 그 테스트(`tests/Carrij.Core.Tests`)는 macOS에서도 빌드·실행된다. 서버(`server/Carrij.Server`)는 Windows·macOS에서 빌드된다
- 운영체제 전용 프로젝트(`Carrij.Windows`·`Carrij.WinApp`·`Carrij.Windows.Tests`, `Carrij.Mac`·`Carrij.MacApp`·`Carrij.Mac.Tests`)는 그 운영체제에서만 빌드·테스트한다. 다른 쪽은 "전용이라 건너뜀"으로 넘어가 바이너리가 생기지 않는다 (`Directory.Build.props`). 한쪽에서 고친 코드가 다른 운영체제 쪽을 깨지 않았는지 볼 때(다른 컴퓨터로 옮기기 전)는 `dotnet build -p:CarrijAllPlatforms=true`로 모두 컴파일한다. 실행과 확인은 그 운영체제에서
- macOS 앱(`app/Carrij.Ui` Avalonia 화면, `app/Carrij.Mac` macOS 구현)은 macOS에서 빌드·실행한다. 서버 감시 프로그램(`carrij-watch`)을 clang으로 빌드하므로 Xcode 명령줄 도구(`xcode-select --install`)가 필요하다

## 빌드와 실행

저장소 루트에서 (PowerShell):

```powershell
cd app
dotnet build -c Release
.\Carrij.WinApp\bin\Release\net10.0-windows\carrij.exe
```

앱을 빌드하면 추론 서버도 함께 빌드돼 출력 폴더의 `server\carrij-server.exe`에 놓이고, 앱이 그것을 띄운다. 처음 실행할 때는 모델(약 2.3GB)을 `%LOCALAPPDATA%\carrij\models`로 내려받느라 몇 분 걸릴 수 있다.

Carrij가 실행 중이면 `bin/`의 exe가 잠겨 빌드가 실패한다. 이때는 프로젝트를 지정해 다른 폴더로 빌드한다: `dotnet build Carrij.WinApp -c Release -o <다른 폴더>` (솔루션 전체에 `-o`를 주면 프로젝트끼리 출력이 겹친다)

서버만 따로 띄우는 방법과 옵션은 [server/README.md](../server/README.md), Mac 상시 서버 설치는 [server/deploy/macos/README.md](../server/deploy/macos/README.md).

macOS 앱 (macOS에서):

```sh
sh tools/mac-app.sh            # out/mac/carrij.app (런타임을 넣은 앱·서버, 서버 감시 프로그램, 이 컴퓨터용 서명)
open out/mac/carrij.app          # 메뉴 막대에 아이콘이 생긴다
```

- 앱과 서버에 .NET 런타임을 넣는다(약 300MB). 넣지 않은 빌드(`dotnet build`의 출력)는 터미널에서만 실행되고 Finder·Spotlight·로그인 자동 실행에서는 바로 끝난다 (`DOTNET_ROOT`가 없어 종료 코드 131)
- `~/Projects` 같은 폴더는 Spotlight에 색인되지 않을 수 있다. Spotlight로 다시 여는 것까지 보려면 번들을 `~/Applications`에 복사해 연다
- 데이터는 `~/Library/Application Support/carrij`, 로그는 `~/Library/Logs/carrij`
- 단축키와 붙여넣기에는 키보드 권한(macOS 27.3부터 "시스템 및 앱 보호 기능 오버라이드"의 모든 앱과 "입력 모니터링", 그 전에는 "손쉬운 사용"), 녹음에는 마이크 권한이 필요하다. 앱이 시작할 때 요청하고, 설정 창의 권한 상자에서 허용하면 필요할 때 앱이 스스로 다시 시작한다. 로그의 "키보드 권한:" 줄에서 무엇이 허용됐는지 보인다
- 번들을 다시 만들면 ad-hoc 서명이 바뀌어 이미 준 권한이 풀린다. 목록의 스위치가 켜져 보여도 옛 빌드의 것이라 듣지 않는다: `tccutil reset ListenEvent app.carrij`(입력 모니터링), `tccutil reset Microphone app.carrij`로 지우고 다시 허용
- 원격 데스크톱으로 Mac을 조작할 때, 그 PC에서도 Carrij가 돌면 같은 단축키를 PC의 Carrij가 먼저 가로챈다. 단축키를 서로 다르게 둔다

## 테스트

```powershell
dotnet test                         # 저장소 루트에서: 앱과 서버 테스트 모두 (carrij.slnx. 다른 운영체제 전용 테스트는 건너뛴다)
dotnet test tests/Carrij.Core.Tests   # 로직·ViewModel 테스트만 (macOS에서도)
dotnet test tests/Carrij.Server.Tests # 서버
dotnet test tests/Carrij.Mac.Tests    # macOS 구현: 서버 프로세스 트리 정리, 보조키 판정 (macOS에서)
```

- Windows 앱 테스트(`Carrij.Windows.Tests`)는 서버 프로세스를 실제로 띄운다. 모델은 곧바로 뜨는 가짜(`--model fake`)를 쓴다
- 실제 모델로 서버 시작·변환·종료를 보려면 (느림):

  ```powershell
  $env:CARRIJ_E2E_MODEL='2.0'; $env:CARRIJ_E2E_WAV='<말소리.wav>'; dotnet test --filter ServerIntegration
  ```

- 앱과 서버를 함께 바꿀 때는 가짜 서버로 HTTP 흐름(페어링, 인증, 받아쓰기)을 먼저 돌려 본다:

  ```sh
  dotnet run --project server/Carrij.Server -- --model fake --no-auth     # 받아쓰기만 (토큰 없이)
  dotnet run --project server/Carrij.Server -- --model fake --remote      # 페어링·기기 토큰 (포트 8765, mDNS로 알림)
  dotnet run --project server/Carrij.Server -- pair                       # 다른 터미널에서: 페어링 코드
  dotnet run --project server/Carrij.Server -- --model fake --remote --hosted   # Windows 앱이 공유하는 서버처럼 (TXT host=app, 업데이트 요청은 알리기만)
  dotnet run --project server/Carrij.Server -- pair --open --json         # 기다리지 않고 코드만 열기 (앱의 "PC 연결"과 같음)
  ```

  받은 오디오의 길이·언어·방식을 문장으로 돌려준다. 앱이 띄우는 이 PC 서버를 가짜로 하려면 `settings.json`의 `server.model`을 `"fake"`로

화면 미리보기 (사용자 화면에 창을 띄우지 않는다):

```sh
dotnet run tools/preview-ui.cs -- <출력 폴더> [--os mac|windows] [--lang ko|en] [장면...]  # macOS·Windows 어디서나
```

## 릴리스 파일

```powershell
pwsh tools/release.ps1
```

앱과 서버 csproj의 `<Version>`이 같아야 한다 (다르면 멈춤. 새 버전이면 두 곳을 먼저 고친다). `out/release/dist`에 Windows 설치 파일(`carrij-app-windows-Setup.exe`, Velopack), 설치 없이 쓰는 zip, 업데이트용 파일(`releases.windows.json`, `*.nupkg`), Mac 서버 묶음과 한 줄 설치 스크립트가 생긴다. 무엇이 들어 있어야 하는지 확인하고, 빠지면 멈춘다. Velopack의 `vpk`는 `dotnet-tools.json`에 있어 스크립트가 복원한다.

올리기는 태그로: 앱(`Carrij.WinApp`·`Carrij.MacApp`)과 서버 csproj의 `<Version>`을 올려 커밋하고 `git tag v<버전> && git push origin v<버전>`. GitHub Actions의 Release 워크플로우(`.github/workflows/release.yml`)가 태그 커밋에서 Windows·macOS CI를 실행하고 둘 다 성공하면 Windows에서 `release.ps1 -Version <버전>`으로 파일을 만든다. Windows 설치·업데이트와 Mac 서버 묶음·서비스 등록을 확인한 뒤 같은 파일을 **초안(draft)** 릴리스에 올린다. 설치·업데이트 확인은 CI의 격리된 Windows runner에서만 무인으로 돌리고, 서버 받아쓰기는 양쪽 모두 가짜 모델을 쓴다. 실제 모델은 위의 별도 수동 테스트가 필요하다. GitHub에서 초안의 파일과 노트를 확인하고 "Publish release"를 누르면 공개된다. 앱의 업데이트 확인과 Mac 한 줄 설치는 공개된 "최신 릴리스"만 보므로, 초안인 동안은 사용자에게 나가지 않는다.

노트는 영어, `---` 줄, 한국어 순서로 쓴다. 앱의 업데이트 카드는 화면 언어 부분의 **첫 목록**(`- ` 항목) 3개까지, 항목마다 첫 문장만 보인다. 가장 알려야 할 변화를 첫 목록 앞쪽에, 첫 문장에 담는다.

손으로 올릴 때(워크플로우를 쓸 수 없을 때): `gh release create v<버전> out/release/dist/* --title "Carrij <버전>" --draft`.

## CI

`main`에 push하거나 PR을 열면 `.github/workflows/ci.yml`이 Windows와 macOS에서 `dotnet build -p:CarrijAllPlatforms=true`(다른 운영체제 쪽 코드도 컴파일)와 `dotnet test`를 돌린다. 운영체제 전용 테스트는 그 운영체제에서만 돈다.

설치 파일로 설치한 Carrij는 `%LOCALAPPDATA%\carrij-app`에 있고, 데이터(`%LOCALAPPDATA%\carrij`)는 소스에서 빌드한 Carrij와 같이 쓴다. 둘을 함께 실행할 수는 없다 (하나만 뜸).

## 폴더

| 폴더 | |
|---|---|
| `server/` | 추론 서버 (`Carrij.Server/`: C#, ONNX Runtime, OpenAI 호환 `/v1/audio/transcriptions`). `deploy/macos/`: Mac 상시 서버 설치 (`setup.sh`는 릴리스의 한 줄 설치) |
| `app/` | 트레이(메뉴 막대) 앱. `Carrij.Core`: 운영체제와 무관한 로직(설정, 단축키 상태 머신, 받아쓰기 흐름, 서버 관리, 업데이트)과 포트. `Carrij.Presentation`: 설정 창 ViewModel. `Carrij.Ui`: Avalonia 공용 화면. `Carrij.Windows`: Windows 구현(키보드 훅, 녹음, 붙여넣기, 서버 프로세스). `Carrij.WinApp`: Windows 앱 조립·트레이. `Carrij.Mac`: macOS 구현. `Carrij.MacApp`: macOS 앱 조립·메뉴 막대 |
| `tests/` | 테스트. `Carrij.Core.Tests`: 로직·ViewModel, `Carrij.Windows.Tests`·`Carrij.Mac.Tests`: 운영체제 구현, `Carrij.Server.Tests`: 서버. 루트의 `carrij.slnx`가 모두 묶는다 |
| `tools/` | 화면 미리보기 (`preview-ui.cs`), 릴리스 파일 만들기 (`release.ps1`), Mac 앱 번들 (`mac-app.sh`) |
| `docs/` | 설계와 결정 기록, 개발 문서 |
