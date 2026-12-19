# 화면 지침

앱의 화면(Mac·Windows 공용 Avalonia `app/Carrij.Ui/`, 트레이·오버레이 창 설정은 `app/Carrij.WinApp`·`app/Carrij.MacApp`)을 바꿀 때 읽는다. 화면마다의 설계는 `docs/DESIGN.md` §4.2·§6.5·§6.7, 그렇게 정한 이유와 바뀐 이력은 `docs/DECISIONS.md`.

## 인상: 종이와 타자기

- 책상 색 바탕(`CanvasBg`)에 모서리가 거의 각진 아이보리 종이 카드(`SurfaceBg`). 어두운 테마는 밤의 수첩. 맨 위 단축키·마이크 카드는 괘선과 빨간 여백 줄이 있는 공책 한 장
- 단축키는 둥근 타자기 키, 음량은 자 눈금, 켬/끔은 빨간 펜 체크, 고른 선택지는 잉크 밑줄. 오버레이는 테마와 관계없이 아이보리 종이 쪽지
- 색·글꼴은 `CarrijTheme.cs`가 밝은·어두운 `ThemeDictionaries`에 같은 키로 넣는다 (`CanvasBg`·`SurfaceBg`·`TextPrimary`·`TextSecondary`·`TextMuted`·`Accent`·`FocusRing`·`Status*` 등, Fluent 기본 키도 덮어씀). XAML에서는 `DynamicResource`로만 가리킨다
- 공용 스타일은 `CarrijStyles.axaml` (주요 단추 `PrimaryButton`, 보조 단추 `ActionButton`, 선택지 `Segment`, 켬/끔 체크 `Switch`, 고르기 목록 ComboBox, 키캡, 포커스 테두리). 새 창도 이것을 쓴다
- 글꼴: 본문 `BodyFont`(Windows는 Segoe UI Variable·맑은 고딕, macOS는 Apple SD Gothic Neo), 제목·장 제목·오버레이 주 문구는 마루 부리 `SerifFont`, 키캡·명령·숫자는 Courier Prime `MonoFont`. 작은 본문에는 마루 부리를 쓰지 않는다(한 굵기뿐이라 위계가 흐려짐)

## 색

- 빨강(`Accent`)은 녹음·켜짐·주요 단추에만 쓴다. 포커스 테두리는 파랑(`FocusRing`)
- 오류·주의·성공·정보는 `Status*` 색(글자·바탕·테두리 묶음). 안내 줄에는 색만이 아니라 아이콘도 붙인다
- 흐린 글자(`TextMuted`)도 읽을 수 있는 대비를 지킨다

## 배치

- 중요한 것을 크게 위에, 드문 것은 접거나(`SettingExpander`) 설정 창 안쪽으로. 기본 컨트롤을 같은 무게로 늘어놓지 않는다
- 설정 한 줄은 `SettingCard`(아이콘·제목·설명·오른쪽 컨트롤), 펼치는 줄은 `SettingExpander`
- 몇 개 중 하나는 `Segment` 묶음(키보드 조작은 `Segments`), 켬/끔은 체크(`Switch` 클래스), 숫자는 슬라이더 대신 − 값 +(`Stepper`)
- 다른 설정 때문에 쓰이지 않는 줄은 숨기지 않고 흐리게 하고, 설명에 이유를 적는다
- 트레이(메뉴 막대) 메뉴는 운영체제 기본 메뉴에 설정·종료만. 새 기능을 트레이에 늘리지 않는다

## 키보드와 스크린리더

- 모든 조작을 키보드로: Tab 순서, 선택지는 Tab 한 번·화살표로, Esc는 가장 안쪽에 열린 것부터 닫기
- 포커스는 파란 테(`FocusRing`)로 보인다. 컨트롤 템플릿을 새로 만들면 `FocusOutline`(또는 `FocusPill`) 테두리를 넣어 `:focus-visible`에서 보이게 한다
- 글자 없는 컨트롤에는 `AutomationProperties.Name`, 보충 설명은 `HelpText`. `SettingCard` 안의 컨트롤은 카드 제목·설명을 자동으로 받는다
- 상태가 바뀌는 안내 줄은 `LiveSetting`으로 스크린리더에 알린다 (`HintLine`)
- 확인: `tools/preview-ui.cs`의 `a11y` 장면이 자동화 트리를 `a11y*.txt`로 남긴다

## 코드

- 무엇을 보일지(글·쓸 수 있는지·안내)와 바꾼 값을 적용하는 일은 `app/Carrij.Presentation`의 ViewModel에 두고, 화면은 바인딩과 그리기만 한다 (구조는 설계 §4.2 "코드 구조")
- 사용자가 바꾼 값은 지금 설정과 다를 때만 적용한다. 설정을 화면에 다시 채울 때 저장이 일어나지 않게 하는 방법이다 (막는 플래그를 두지 않는다)
- 안내 줄은 ViewModel의 `Hint`(글·종류·알릴지)로 내고 창이 그린다 (아이콘·색·스크린리더 알림). 같은 글이어도 보일 때마다 다시 알린다
- 색은 `DynamicResource`로 칠한다 (테마가 바뀌면 따라가게)
- 창 이벤트(활성화, Esc)는 ViewModel 메서드로 넘기고 할 일은 ViewModel이 정한다 (`OnWindowActivated`, `HandleEscape`). 대화 상자도 같다 (`ServerChoiceViewModel`)
- 패널에 자식을 넣던 목록(키캡, 음량 눈금, 서버 목록 등)은 `PlainItems`로: 스크린리더에 목록으로 읽히지 않고 Tab에 서지 않아 패널과 같다
- 고르기 칸은 ComboBox 대신 `PickBox`로: 목록이 닫혀 있으면 휠로 고른 것이 바뀌지 않고 창이 스크롤된다 (ComboBox는 포커스가 있으면 휠로 항목을 바꿔, 설정 창을 스크롤하다 마이크가 모르게 바뀌었다)

## Avalonia 화면 (`app/Carrij.Ui`)

- 바인딩에는 모두 `x:DataType`(컴파일 바인딩). 경로 오타는 빌드가 잡는다
- 색·글꼴은 `CarrijTheme.cs`가 `ThemeDictionaries`(밝은·어두운)에 같은 키로 넣고, 공용 스타일은 `CarrijStyles.axaml`. `DynamicResource`로 가리킨다. 테마는 시스템을 따른다. 앱과 미리보기는 `UiTheme.Apply`로만 준비한다
- 아이콘은 `Icons.axaml`의 경로 키(`IconServer` 등). 글리프 글자를 쓰지 않는다
- 안내 줄은 `HintLine`(아이콘·색·스크린리더 알림). 줄을 접어도 보여야 하는 경고는 `SettingCard`·`SettingExpander`의 `Notice`(설명 바로 아래). 스크린리더가 글자 대신 정해 준 이름을 읽어야 하는 글은 `NamedText` (Avalonia `TextBlock`은 이름을 무시하고 글자를 읽는다)
- 운영체제마다 다른 창 일(제목 표시줄, 오버레이의 활성화하지 않는 창·놓을 화면)은 한 곳(`UiPlatform`, `IOverlayPlatform`)에서. 문구는 ViewModel이 `PlatformConventions`로 낸다

## 문구

- 화면에 나오는 글은 모두 `UiText`(`app/Carrij.Core/Text/`)에 두고 `KoreanText`·`EnglishText`를 함께 채운다. axaml에서는 `{Binding X, Source={x:Static t:UiText.Current}}`. 코드나 axaml에 문구를 바로 쓰지 않는다 (로그는 예외, 한국어)
- 문장을 조각으로 이어 붙이지 않는다. 값이 들어가는 문장은 매개변수가 있는 멤버 하나로
- 영어: 짧고 평이한 미국 영어, 제목·단추는 sentence case("Restart now"), 앱 이름은 `Carrij`. 언어 이름은 늘 자기 언어로("한국어", "English")
- 영어 문구가 길다. 고정 너비로 잘리지 않게 하되 한국어 화면이 바뀌지 않는 방법으로

## 확인

- `tools/preview-ui.cs`로 밝은·어두운 테마를 캡처해 보고 나서 끝났다고 한다. 문구를 바꿨으면 `--lang en`도 (사용자 화면에 창을 띄우지 않는다, `AGENTS.md` "검증"). Mac에서도 돌고, `--os mac|windows`로 제목 표시줄과 문구를 고른다
- 새 화면이나 상태는 `tools/preview-ui.cs`에 장면을 더해 캡처한다
- 트레이 메뉴와 오버레이 창의 운영체제 설정(포커스를 뺏지 않음, 클릭 통과)은 미리보기로 볼 수 없어 실제 앱에서 확인한다
