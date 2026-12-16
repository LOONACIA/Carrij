![voxt](docs/images/banner.png)

# voxt

AI 에이전트(Claude Code 등)에 프롬프트를 말로 입력하는 Windows 받아쓰기 앱입니다.
Ctrl+Win을 누른 채 말하면 [Cohere Transcribe 2](https://huggingface.co/CohereLabs/cohere-transcribe-2.0)가 받아써서 지금 포커스된 입력창에 붙여넣습니다.
음성 인식은 이 PC(로컬 모드)나 집 안의 다른 컴퓨터(원격 모드, 예: 모니터 없는 Mac)에서 하며, 녹음을 인터넷 서비스로 보내지 않습니다.

## 설치

[GitHub Release](https://github.com/LOONACIA/voxt/releases/latest)에서 `voxt-app-win-Setup.exe`를 받아 실행합니다.

- Windows 10/11 (64비트). 관리자 권한이 필요 없고, .NET 등을 따로 설치하지 않아도 됩니다
- 설치 파일에 서명이 없어 처음에 "Windows의 PC 보호" 창이 뜹니다. **추가 정보 → 실행**을 누르세요
- 설치가 끝나면 voxt가 바로 실행되고 설정 창이 열립니다. 시작 메뉴에도 voxt가 생깁니다
- 새 버전이 나오면 알림이 뜹니다. 설정 창의 **업데이트**를 누르면 받아서 다시 시작합니다 (저절로 바뀌지 않음)
- 지우기: Windows 설정 → 앱 → 설치된 앱 → voxt. 설정과 모델(`%LOCALAPPDATA%\voxt`)은 남으니 필요 없으면 직접 지우세요
- 설치 없이 쓰려면 `voxt-app-win-Portable.zip`을 풀어 `voxt.exe`를 실행합니다
- 이 PC에서 돌릴 때는 CPU로 받아씁니다. 모델은 처음 받기 전에 `2.0`(2B, 정확)과 `nano`(450M, 가볍고 빠름) 중에서 고릅니다. 나중에 설정 창의 모델 칸에서 바꾸고, "고급"의 "받은 모델"에서 쓰지 않는 모델을 지울 수 있습니다.

처음 실행하면 설정 창이 "어디서 받아쓸까요?"를 묻습니다. 고르기 전에는 아무것도 받지 않습니다.
- **이 PC에서**: 모델(2.0은 약 2.3GB)을 받습니다. 몇 분 걸리고, 트레이 아이콘에 마우스를 올리면 "모델 받는 중 (…%)"처럼 진행이 보이며 "준비됨"이 되면 쓸 수 있습니다. 받는 중에 "그만 받기"를 누르면 멈추고, 나중에 다시 고르면 받은 데서부터 이어 받습니다
- **다른 컴퓨터의 서버**: 아래 "원격 모드"처럼 연결합니다. 이 PC에는 모델을 받지 않습니다

### 원격 모드

음성 인식 서버를 다른 컴퓨터에서 계속 실행해 두면, 여러 PC의 voxt가 녹음을 그 서버로 보냅니다. GPU가 없는 노트북 같은 환경에서도 큰 모델(2.0)을 쓸 수 있습니다.

1. PC의 voxt 설정 창 → 받아쓰기 → **음성 인식 서버**에서 "원격 서버"를 고르고 "Mac에 새로 설치"의 **명령 복사**를 누릅니다.
2. Apple Silicon Mac의 터미널(또는 SSH)에 붙여 넣습니다. 서버를 설치(이미 있으면 업데이트)하고, 끝나면 PC가 서버를 찾아 저절로 연결합니다. 코드를 입력하지 않아도 됩니다. 명령은 30분 동안 한 번만 쓸 수 있습니다
   - 비밀번호 없이 서비스로 등록해 로그인하면 켜집니다(재부팅 뒤에도). 자세한 것은 [`server/deploy/macos/README.md`](server/deploy/macos/README.md), Windows 서버는 [`server/README.md`](server/README.md)의 "원격 서버로 실행"
   - 이미 설치한 서버면: 같은 곳의 "찾기"로 찾은 서버를 골라 "연결"합니다. 그 화면의 짧은 명령(`sh ~/voxt-server/pair.sh --accept …`)을 서버 터미널에 붙여 넣으면 저절로 연결되고, 서버에서 `sh ~/voxt-server/pair.sh`로 받은 숫자 6자리(5분 유효)를 입력해도 됩니다
3. 트레이에 "준비됨 (2.0, GPU, <서버 이름>)"이 나오면 연결된 것입니다. "이 PC"를 고르면 로컬 모드로 돌아갑니다. 원격 서버 연결은 기억해 두므로, 나중에 "원격 서버"로 다시 바꾸면 코드 없이 다시 붙습니다.

서버는 평문 HTTP로 통신하므로 개인 네트워크 안에서만 쓰는 것을 권장합니다. 서버의 IP가 바뀌면 voxt가 mDNS로 다시 찾아 연결합니다. 원격 모드에서 설정 창의 모델 칸은 서버의 모델을 바꿉니다 (그 서버를 쓰는 모든 PC에 적용). 서버의 받은 모델도 "고급"에서 지울 수 있습니다.

## 사용법

| 동작 | 결과 |
|---|---|
| Ctrl+Win을 누른 채 말하고 뗀다 | 받아써서 붙여넣기 |
| Ctrl+Win을 짧게 탭 → 말하기 → 다시 탭 | 손을 떼고 받아쓰기 (최대 5분) |
| 녹음 중 Esc | 취소 (Esc는 대상 앱에 전달되지 않음) |
| 녹음 중 Ctrl+Win+다른 키 | 녹음 취소, Windows 단축키는 그대로 동작 |

단축키는 설정 창에서 바꿉니다. Ctrl+Win처럼 보조키 두 개를 쓰거나, Alt+Caps Lock처럼 보조키에 일반 키 하나를 더할 수 있습니다. 일반 키를 더한 조합은 보조키를 먼저 누르고 일반 키를 마지막에 누르며, 이 키는 다른 앱에 전달되지 않습니다 (Caps Lock이면 대소문자가 바뀌지 않음).

### 붙여넣기

- Enter는 누르지 않습니다. 붙여넣은 내용을 확인한 뒤 직접 보내세요.
- 관리자 권한 창에는 붙여넣을 수 없어 클립보드에만 넣습니다. Ctrl+V로 직접 붙여넣으세요.
- 원래 클립보드 내용(텍스트·이미지·파일 목록)은 붙여넣은 뒤 되돌립니다. 받아쓴 텍스트는 Win+V 기록에 남지 않습니다.
- 골라 둔 마이크가 연결돼 있지 않으면 Windows 기본 마이크로 녹음하고, 오버레이에 "기본 마이크"라고 표시합니다.

### 트레이와 설정 창

- 트레이 아이콘을 누르면 설정·종료 메뉴가 뜹니다. 아이콘은 타자기 키 모양으로, 진한 잉크 테에 "v"가 대기, 빨간 테에 빨간 점이 녹음, 황토 테에 점 세 개가 변환, 흐린 테에 흐린 "v"가 로딩, 빨간 테에 "!"가 오류입니다. 마우스를 올리면 상태가 글자로 나옵니다.
- 설정 창은 트레이 메뉴의 "설정"을 누르거나, 트레이 아이콘을 두 번 누르거나, 실행 중에 `voxt.exe`를 다시 실행하면 열립니다.
- 설정 창에서는 단축키(원하는 조합을 직접 눌러 입력), 마이크와 마이크 테스트, 모델·언어, 녹음 길이, 붙여넣기 설정을 바꿀 수 있고, 바꾸면 바로 적용됩니다. 모델을 바꾸면 서버가 다시 시작됩니다.
- 바꾼 값은 곧바로 `%LOCALAPPDATA%\voxt\settings.json`에 저장되며, 파일에 적어 둔 주석과 다른 값은 그대로 둡니다.
- 설정 창에 없는 값(서버 장치, 시간 제한 등)은 설정 창 "고급"의 `settings.json` 단추로 파일을 열어 고친 뒤 voxt를 다시 시작하세요.
- 로그는 `%LOCALAPPDATA%\voxt\logs\`에 남습니다 ("고급"의 "로그 폴더"). 받아쓴 내용은 로그에 기록하지 않습니다.

## 개발

빌드, 테스트, 릴리스 파일 만들기, 폴더 구조는 [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)를 보세요.

## 라이선스

voxt는 MIT 라이선스입니다 ([LICENSE](LICENSE)). 함께 배포하는 구성 요소와 글꼴의 라이선스는 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)에 있습니다. 음성 인식 모델(Cohere Transcribe 2.0)은 배포 파일에 들어 있지 않고 처음 실행할 때 Hugging Face에서 받으며, Apache License 2.0을 따릅니다.

## 글꼴

앱에 넣어 함께 배포하는 글꼴입니다. 원본 그대로 넣었으며, 라이선스 전문은 `app/Voxt/Fonts/OFL-*.txt`에 있습니다.

| 글꼴 | 저작권 | 라이선스 |
|---|---|---|
| 마루 부리 (MaruBuri) Regular | © NAVER Corp., NAVER Cultural Foundation ([hangeul.naver.com/font](https://hangeul.naver.com/font)) | SIL Open Font License 1.1 |
| Courier Prime Regular, Bold | © 2015 The Courier Prime Project Authors ([github.com/quoteunquoteapps/CourierPrime](https://github.com/quoteunquoteapps/CourierPrime)) | SIL Open Font License 1.1 |
