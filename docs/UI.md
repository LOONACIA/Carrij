# 화면 지침

앱의 화면(Windows WPF `app/Voxt/UI/`, Mac·Windows 공용 Avalonia `app/Voxt.Ui/`)을 바꿀 때 읽는다. 아래 원칙은 둘 다에 적용한다. Avalonia 화면은 WPF 겉모습에 묶이지 않고 새로 디자인해도 된다 (2026-12-17 결정). 화면마다의 설계는 `docs/DESIGN.md` §4.2·§6.5·§6.7, 그렇게 정한 이유와 바뀐 이력은 `docs/DECISIONS.md`.

## 인상: 종이와 타자기

- 아이보리 종이(어두운 테마는 밤의 수첩)에 잉크 글자, 빨강은 타자기 리본
- 색은 `UI/Paper.cs`가 창 리소스에 넣는다 (`PaperDesk`·`PaperSheet`·`Ink`·`InkSoft`·`InkFaint`·`Ribbon`·`Danger` 등, Fluent 기본 키도 덮어씀). XAML에서는 `DynamicResource`로만 가리킨다 (테마가 바뀌면 다시 넣으므로)
- 공용 스타일은 `UI/PaperStyles.xaml` (종이 `Sheet`, 잉크 단추 `InkButton`, 선택지 `Segment`, 고르기 목록 `PaperCombo`(합친 창의 ComboBox에 저절로), 키캡, 포커스 테두리). 새 창도 이것을 합쳐 쓴다
- 글꼴: 본문 Segoe UI·맑은 고딕, 제목은 세리프(`Serif`), 작은 머리글·숫자는 타자기(`Typewriter`)

## 색

- 빨강(`Ribbon`)은 고른 것(선택지 밑줄·체크)·녹음·닫기 단추에만 쓴다
- 오류는 리본 빨강과 다른 색(`Danger`), 주의는 황토(`InkAmber`). 안내 줄에는 색만이 아니라 아이콘도 붙인다
- 흐린 글자(`InkFaint`)도 읽을 수 있는 대비를 지킨다

## 배치

- 중요한 것을 크게 위에, 드문 것은 접거나(`SettingExpander`) 설정 창 안쪽으로. 기본 컨트롤을 같은 무게로 늘어놓지 않는다
- 설정 한 줄은 `SettingCard`(아이콘·제목·설명·오른쪽 컨트롤), 펼치는 줄은 `SettingExpander`
- 몇 개 중 하나는 `Segment` 묶음(키보드 조작은 `Segments`), 켬/끔은 투표용지 체크(`Switch`), 숫자는 슬라이더 대신 − 값 +(`Stepper`)
- 다른 설정 때문에 쓰이지 않는 줄은 숨기지 않고 흐리게 하고, 설명에 이유를 적는다
- 트레이 메뉴는 설정·종료만. 새 기능을 트레이에 늘리지 않는다

## 키보드와 스크린리더

- 모든 조작을 키보드로: Tab 순서, 선택지는 Tab 한 번·화살표로, Esc는 가장 안쪽에 열린 것부터 닫기
- 포커스는 잉크 테(`InkFocus`)로 보인다. 컨트롤 스타일을 새로 만들면 `FocusVisualStyle`도 지정한다
- 글자 없는 컨트롤에는 `AutomationProperties.Name`, 보충 설명은 `HelpText`. `SettingCard` 안의 컨트롤은 카드 제목·설명을 자동으로 받는다
- 상태가 바뀌는 안내 줄은 `LiveSetting`으로 스크린리더에 알린다
- 확인: `tools/preview.cs`의 `a11y` 장면이 UI 자동화 트리를 `a11y.txt`로 남긴다

## 코드

- 무엇을 보일지(글·쓸 수 있는지·안내)와 바꾼 값을 적용하는 일은 `app/Voxt.Presentation`의 ViewModel에 두고, 화면은 바인딩과 그리기만 한다 (구조는 설계 §4.2 "코드 구조")
- 사용자가 바꾼 값은 지금 설정과 다를 때만 적용한다. 설정을 화면에 다시 채울 때 저장이 일어나지 않게 하는 방법이다 (막는 플래그를 두지 않는다)
- 안내 줄은 ViewModel의 `Hint`(글·종류·알릴지)로 내고 창이 그린다 (아이콘·색·스크린리더 알림). 같은 글이어도 보일 때마다 다시 알린다
- 색은 `DynamicResource`나 코드 비하인드의 `SetResourceReference`로 칠한다 (테마가 바뀌면 따라가게). 스타일이 없던 요소에 트리거를 넣으려고 지역 `Style`을 붙이지 않는다
- 창 이벤트(활성화, Esc)는 ViewModel 메서드로 넘기고 할 일은 ViewModel이 정한다 (`OnWindowActivated`, `HandleEscape`). 대화 상자도 같다 (`ServerChoiceViewModel`)
- 패널에 자식을 넣던 목록(키캡, 음량 눈금, 서버 목록 등)은 `PlainItems`로: 스크린리더에 목록으로 읽히지 않고 Tab에 서지 않아 패널과 같다

## Avalonia 화면 (`app/Voxt.Ui`)

- 바인딩에는 모두 `x:DataType`(컴파일 바인딩). 경로 오타는 빌드가 잡는다
- 색·글꼴은 `VoxtTheme.cs`가 `ThemeDictionaries`(밝은·어두운)에 같은 키로 넣고, 공용 스타일은 `VoxtStyles.axaml`. `DynamicResource`로 가리킨다. 테마는 시스템을 따른다. 앱과 미리보기는 `UiTheme.Apply`로만 준비한다
- 아이콘은 `Icons.axaml`의 경로 키(`IconServer` 등). 글리프 글자를 쓰지 않는다
- 안내 줄은 `HintLine`(아이콘·색·스크린리더 알림). 스크린리더가 글자 대신 정해 준 이름을 읽어야 하는 글은 `NamedText` (Avalonia `TextBlock`은 이름을 무시하고 글자를 읽는다)
- 운영체제마다 다른 창 일(제목 표시줄, 오버레이의 활성화하지 않는 창·놓을 화면)은 한 곳(`UiPlatform`, `IOverlayPlatform`)에서. 문구는 ViewModel이 `PlatformConventions`로 낸다

## 확인

- `tools/preview.cs`로 밝은·어두운 테마를 캡처해 보고 나서 끝났다고 한다 (사용자 화면에 창을 띄우지 않는다, `AGENTS.md` "검증")
- 새 화면이나 상태는 `tools/preview.cs`에 장면을 더해 캡처한다
- Avalonia 화면은 `tools/preview-ui.cs` (Mac에서도 돈다, `--os mac|windows`로 제목 표시줄과 문구를 고름). 장면 이름·파일 이름은 WPF 미리보기와 같다
