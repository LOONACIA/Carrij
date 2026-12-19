![Carrij](docs/images/banner.png)

# Carrij

[English](README.md) · **한국어**

단축키를 누른 채 말하면 받아써서 지금 쓰던 창에 붙여 넣는 Windows 받아쓰기 앱입니다.
AI 에이전트(Claude Code 등)에 프롬프트를 말로 입력하려고 만들었지만, 메신저·메일·문서·검색창처럼 글을 쓰는 곳이면 어디서나 쓸 수 있습니다.

- 받아쓰기는 [Cohere Transcribe 2](https://huggingface.co/CohereLabs/cohere-transcribe-2.0)로 합니다. "이 함수 refactor해줘"처럼 한국어와 영어를 섞어 말해도 됩니다
- 음성 인식은 이 PC나 집 안의 다른 컴퓨터에서 합니다. 녹음을 인터넷 서비스로 보내지 않습니다

## 지원 운영체제

| 역할 | Windows | macOS |
|---|---|---|
| **Carrij 앱** (단축키를 누르고 말하는 PC) | Windows 10/11 64비트 | 아직 배포하지 않습니다 (서명 문제가 풀릴 때까지) |
| **원격 서버** (다른 PC의 받아쓰기를 맡는 컴퓨터) | Windows 10/11 64비트. Carrij 앱의 "같은 네트워크에 공유" | macOS 14 이상, Apple Silicon. 터미널 한 줄 설치 |

- 받아쓰기는 Carrij 앱이 깔린 Windows PC 자신(이 PC)이나 같은 네트워크의 원격 서버에서 합니다
- GPU가 있으면 GPU로 받아씁니다 (Windows는 Vulkan, Mac은 Metal). Windows는 GPU 드라이버가 Vulkan을 지원하면 되고, GPU가 없거나 GPU로 불러오지 못하면 CPU로 받아씁니다
- Intel Mac과 Linux는 지원하지 않습니다

## 설치

[GitHub Release](https://github.com/LOONACIA/Carrij/releases/latest)에서 `carrij-app-windows-Setup.exe`를 받아 실행합니다.

- 관리자 권한이나 .NET 설치는 필요 없습니다
- 설치 파일에 서명이 없어 처음에 "Windows의 PC 보호" 창이 뜹니다. **추가 정보 → 실행**을 누르세요
- 새 버전이 나오면 알림이 뜨고, 설정 창의 **업데이트**를 눌러야 바뀝니다
- 지우기: Windows 설정 → 앱 → 설치된 앱 → Carrij. 설정과 모델(`%LOCALAPPDATA%\carrij`)은 남으니 필요 없으면 직접 지우세요
- 설치 없이 쓰려면 `carrij-app-windows-Portable.zip`을 풀어 `carrij.exe`를 실행합니다

처음 실행하면 설정 창이 "어디서 받아쓸까요?"를 묻습니다. 고르기 전에는 아무것도 받지 않습니다.
- **이 PC에서**: GPU가 있으면 GPU로, 없으면 CPU로 받아씁니다. 모델 `2.0`(2B, GPU 약 1.7GB·CPU 약 2.3GB, 정확)과 `nano`(450M, 가볍고 빠름) 중 하나를 골라 받습니다. 받는 상황은 트레이 아이콘에 마우스를 올리면 보입니다. "준비됨"이 나오면 쓸 수 있습니다
- **Carrij 서버에 연결**: 같은 네트워크의 Carrij 서버에 연결하거나 서버를 새로 설치합니다(아래 "원격 모드"). 이 PC에는 모델을 받지 않습니다

## 원격 모드

다른 컴퓨터에 음성 인식 서버를 켜 두고 여러 PC의 Carrij가 함께 씁니다. GPU가 없는 노트북에서도 큰 모델(2.0)을 쓸 수 있습니다. 서버는 Mac과 Windows PC 중에서 고릅니다.

|  | Mac 서버 | Windows 서버 |
|---|---|---|
| 설치 | 터미널 한 줄 (서비스로 등록) | 그 PC에 Carrij 앱을 설치하고 "같은 네트워크에 공유" |
| 받아쓰기 | GPU (Metal) | GPU (Vulkan), 없으면 CPU |
| 언제 켜져 있나 | 설치한 사용자가 Mac에 로그인해 있는 동안 (화면을 잠가도 됨, 비정상 종료되면 다시 띄움) | 그 PC에서 Carrij 앱이 실행 중일 때만 |
| PC 연결 | 설치 명령에 연결 값이 들어 있어 저절로, 또는 서버 터미널의 명령 | 서버 PC 설정 창의 숫자 6자리 |
| 서버 업데이트 | PC의 설정 창에서 **서버 업데이트** | 서버 PC에서 Carrij 앱을 업데이트 |

어느 쪽이든 연결한 PC의 트레이에 "준비됨 (<모델>, <장치>, <서버 이름>)"이 나오면 연결된 것입니다. 연결은 기억해 두므로 "이 PC"로 바꿨다가 돌아와도 다시 연결할 필요가 없습니다.

### Mac을 서버로

1. PC의 Carrij 설정 창 **음성 인식 서버**에서 "원격 서버"를 고르고, "Mac에 새로 설치"의 **명령 복사**를 누릅니다
2. Mac의 터미널(또는 SSH)에 붙여 넣습니다. 명령이 서버를 설치하고 서비스로 등록합니다. 끝나면 PC가 서버를 찾아 저절로 연결합니다. 명령은 30분 동안 한 번만 쓸 수 있습니다
   - 이미 설치한 서버는 "찾기"로 찾아 "연결"을 누르고, 그 화면의 짧은 명령을 Mac 터미널에 붙여 넣습니다
   - 자세한 것은 [`server/deploy/macos/README.md`](server/deploy/macos/README.md), 서버를 명령줄로 직접 띄우려면 [`server/README.md`](server/README.md)
3. 업데이트: 서버가 PC의 Carrij보다 예전 버전이면 설정 창 맨 위에 알림이 뜹니다. **서버 업데이트**를 누르면 서버가 새 버전을 받아 다시 시작합니다. 설정과 연결한 PC, 모델은 그대로 남습니다. 서비스로 설치하지 않고 손으로 띄운 서버라면 단추가 **명령 복사**로 바뀝니다. 복사한 명령을 Mac 터미널에 붙여 넣으세요

### Windows PC를 서버로

1. 서버로 쓸 PC에 Carrij를 설치하고, 설정 창에서 **같은 네트워크에 공유**를 켭니다. 방화벽 규칙을 추가하려고 Windows가 관리자 확인을 한 번 묻습니다
2. 다른 PC의 설정 창에서 "원격 서버" → "찾기"로 그 PC를 고르고, 서버 PC의 **PC 연결**이 보여 주는 숫자 6자리를 입력합니다
3. 서버는 그 PC의 Carrij 앱 안에서 돌므로, 앱을 끄면 서버도 꺼집니다. 서버만 켜 두는 Windows 컴퓨터도 Carrij를 설치해 같은 방법으로 씁니다 (그 PC에서도 단축키와 트레이가 함께 실행됩니다)
4. Windows가 지금 네트워크를 "공용"으로 보고 있으면 다른 PC가 닿지 못합니다(설정 창에 경고가 뜹니다). Windows 설정 → 네트워크 및 인터넷에서 "개인 네트워크"로 바꾸세요
5. 업데이트: 다른 PC에서 업데이트를 부탁하면 서버 PC에 알림이 갑니다. 서버 PC에서 Carrij를 업데이트하면 서버도 함께 바뀝니다

### 주의

- 서버는 평문 HTTP로 통신합니다. 녹음, 받아쓴 글, PC마다의 접속 토큰이 암호화되지 않고 오가니 믿을 수 있는 개인 네트워크 안에서만 쓰세요
- 원격 모드에서 모델을 바꾸면 그 서버를 쓰는 모든 PC에 적용됩니다

## 사용법

| 동작 | 결과 |
|---|---|
| 단축키를 누른 채 말하고 뗀다 | 받아써서 붙여넣기 |
| 단축키를 짧게 탭 → 말하기 → 다시 탭 | 손을 떼고 받아쓰기 (최대 5분) |
| 녹음 중 Esc | 취소 (Esc는 대상 앱에 전달되지 않음) |
| 단축키를 누른 채 다른 키 | 녹음 취소, 그 키 조합(Windows 단축키 등)은 그대로 동작 |

단축키는 처음에 Ctrl+Win이고, 설정 창에서 원하는 조합을 직접 눌러 바꿉니다 (예: Alt+Caps Lock, F13~F24).

- Enter는 누르지 않습니다. 붙여 넣은 내용을 확인한 뒤 직접 보내세요
- 관리자 권한 창에는 붙여 넣을 수 없어 클립보드에만 넣습니다. Ctrl+V로 붙여 넣으세요
- 붙여 넣은 뒤 원래 클립보드 내용을 되돌려 놓고, 받아쓴 글은 Win+V 기록에 남기지 않습니다

### 트레이와 설정 창

- 녹음 중·받아쓰는 중·오류는 화면 아래의 작은 창(오버레이)으로 보입니다. 이 창은 포커스를 가져가지 않습니다
- 트레이 아이콘에 마우스를 올리면 지금 상태가 보이고, 누르면 설정·종료 메뉴가, 두 번 누르면 설정 창이 열립니다
- 설정 창에서는 단축키, 마이크, 모델, 언어, 받아쓰기 방식, 자동 실행 등을 바꿉니다. 바꾸면 바로 적용됩니다
- 화면은 Windows 표시 언어가 한국어면 한국어, 그 밖에는 영어로 나옵니다. "고급 → 화면 언어"에서 바꿀 수 있습니다 (Carrij를 다시 시작하면 적용)
- 설정은 `%LOCALAPPDATA%\carrij\settings.json`에 저장됩니다. 설정 창에 없는 값(서버 폴더, 시간 제한 등)은 "고급"에서 이 파일을 열어 고친 뒤 Carrij를 다시 시작하세요
- 로그는 `%LOCALAPPDATA%\carrij\logs\`에 남고, 받아쓴 내용은 기록하지 않습니다

## 개발

빌드, 테스트, 릴리스 파일 만들기, 폴더 구조는 [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)를 보세요.

## 라이선스

Carrij는 MIT 라이선스입니다 ([LICENSE](LICENSE)). 함께 배포하는 구성 요소와 글꼴의 라이선스는 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)에 있습니다. 음성 인식 모델(Cohere Transcribe 2.0)은 배포 파일에 들어 있지 않고 처음 실행할 때 Hugging Face에서 받으며, Apache License 2.0을 따릅니다.

## 글꼴

앱에 원본 그대로 넣어 함께 배포하는 글꼴입니다. 라이선스 전문은 `app/Carrij.Ui/Fonts/`의 `OFL-*.txt`에 있습니다.

| 글꼴 | 저작권 | 라이선스 |
|---|---|---|
| 마루 부리(MaruBuri) Regular | © NAVER Corp., NAVER Cultural Foundation ([hangeul.naver.com/font](https://hangeul.naver.com/font)) | SIL Open Font License 1.1 |
| Courier Prime Regular, Bold | © 2015 The Courier Prime Project Authors ([github.com/quoteunquoteapps/CourierPrime](https://github.com/quoteunquoteapps/CourierPrime)) | SIL Open Font License 1.1 |
