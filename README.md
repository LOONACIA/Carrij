# voxt

AI 에이전트(Claude Code 등)에 프롬프트를 말로 입력하는 Windows 받아쓰기 앱.
Ctrl+Win을 누른 채 말하면 [Cohere Transcribe 2](https://huggingface.co/CohereLabs/cohere-transcribe-2.0)가 받아써서 지금 포커스된 입력창에 붙여넣는다. 모든 처리는 PC 안에서 한다.

설계: [docs/DESIGN.md](docs/DESIGN.md) · 모델 검증 결과: [spike/FINDINGS.md](spike/FINDINGS.md)

## 준비

- Windows 10/11, [.NET 10 SDK](https://dotnet.microsoft.com/download), [uv](https://docs.astral.sh/uv/)
- NVIDIA GPU가 있으면 `2.0`(2B) 모델을 CUDA로, 없으면 `nano`(450M) 모델을 CPU로 쓴다

```powershell
cd server
uv sync                      # 추론 서버 환경 (처음 한 번)
cd ..\app
dotnet build -c Release
.\Voxt\bin\Release\net10.0-windows\voxt.exe
```

처음 실행하면 모델을 내려받느라 몇 분 걸릴 수 있다. 트레이 아이콘이 회색이 되면 준비된 것.

## 사용법

| 동작 | 결과 |
|---|---|
| Ctrl+Win을 누른 채 말하고 뗀다 | 받아써서 붙여넣기 |
| Ctrl+Win을 짧게 탭 → 말하기 → 다시 탭 | 손을 떼고 받아쓰기 (최대 5분) |
| 녹음 중 Esc | 취소 (Esc는 대상 앱에 전달되지 않음) |
| 녹음 중 Ctrl+Win+다른 키 | 녹음 취소, Windows 단축키는 그대로 동작 |

- Enter는 누르지 않는다. 붙여넣은 내용을 확인한 뒤 직접 보낸다
- 관리자 권한 창에는 붙여넣을 수 없어 클립보드에만 넣는다 (Ctrl+V로 직접 붙여넣기)
- 원래 클립보드 내용(텍스트·이미지·파일 목록)은 붙여넣은 뒤 되돌린다. 받아쓴 텍스트는 Win+V 기록에 남지 않는다
- 트레이 메뉴: 최근 기록 다시 복사, 마지막 녹음 다시 변환, 모델(2.0/nano)·언어·받아쓰기 방식(clean/verbatim)·마이크 바꾸기, 설정 창, Windows 시작 시 자동 실행, 서버 다시 시작, 설정 파일·로그 폴더 열기
- **설정 창**: 트레이 아이콘을 더블클릭하거나, voxt가 실행 중일 때 `voxt.exe`를 다시 실행하면 열린다. 단축키(원하는 조합을 직접 눌러 입력), 마이크와 마이크 테스트, 모델·언어, 녹음 길이, 붙여넣기 설정을 바꾸는 즉시 적용한다
- 트레이와 설정 창에서 바꾼 값은 `settings.json`에 바로 저장된다 (파일의 주석과 다른 값은 그대로 둔다). 모델을 바꾸면 서버가 다시 시작된다
- 마이크를 골라 두었는데 그 장치가 없으면 Windows 기본 장치로 녹음하고 오버레이에 "기본 마이크"라고 표시한다

트레이 아이콘 색: 회색 대기 · 빨강 녹음 · 주황 변환 · 파랑 로딩 · 진한 빨강(!) 오류

## 설정

`%LOCALAPPDATA%\voxt\settings.json` (처음 실행할 때 기본값으로 만든다. 파일을 직접 고쳤으면 voxt를 다시 시작)

```jsonc
{
  "hotkey": ["Ctrl", "Win"],        // Ctrl, Win, Alt, Shift, LCtrl·RWin 등, F1~F24, 0x가상키코드
  "holdThresholdMs": 300,           // 이보다 짧게 누르면 탭 모드
  "shortClipSeconds": 4,            // 이보다 짧은 녹음은 언어를 shortClipLanguage로 지정
  "shortClipLanguage": "ko",
  "language": "auto",              // auto, ko, en 등. auto일 때만 짧은 녹음 규칙 적용
  "transcriptMode": "clean",        // clean 또는 verbatim
  "server": {
    "model": "2.0",                 // 2.0, nano 또는 Hugging Face 모델 ID
    "device": "auto",               // auto, cuda, cpu
    "url": null, "token": null      // 외부 서버에 연결할 때
  },
  "paste": { "autoPaste": true, "restoreClipboard": true, "restoreDelayMs": 500 }
}
```

로그: `%LOCALAPPDATA%\voxt\logs\voxt.log` (받아쓴 내용은 남기지 않음)

## 개발

```powershell
cd server; .venv\Scripts\python.exe -m pytest          # 서버 API 테스트
cd app; dotnet test                                     # 단축키 상태 머신, 오디오 변환, 설정
$env:VOXT_E2E='1'; dotnet test --filter ServerIntegration   # 실제 모델로 서버 시작·변환·종료
```

| 폴더 | |
|---|---|
| `server/` | Python 추론 서버 (FastAPI, OpenAI 호환 `/v1/audio/transcriptions`) |
| `app/` | C# WPF 트레이 앱 (단축키, 녹음, 오버레이, 붙여넣기, 서버 프로세스 관리) |
| `spike/` | 모델 검증 스크립트와 결과 |
| `docs/` | 설계 문서 |
