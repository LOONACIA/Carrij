namespace Carrij;

public sealed partial class KoreanText
{
    public override string PreviewDefault => "기본 마이크로 녹음";
    public override string PreviewDisconnected => "고른 마이크가 연결돼 있지 않음";
    public override string PreviewServerError => "서버에 연결할 수 없음 · 다시 말해 주세요";
    public override string PreviewShortcut => "미리보기에서는 단축키를 등록하지 않습니다";
    public override string PreviewInstance => "맥미니._carrij._tcp.local";
    public override string PreviewMac => "맥미니";
    public override string PreviewExit => "서버가 종료됐습니다 (코드 1). 모델 파일을 받지 못했습니다: 네트워크에 연결할 수 없음";
    public override string PreviewLoad => "모델 로딩 실패: 디스크 공간이 부족합니다";
    public override string PreviewLaptop => "노트북";
    public override string PreviewPC => "거실 PC";
    public override string PreviewWifi => "카페 Wi-Fi";
    public override string PreviewHelpLabel(string? value) => $"  도움말={value}";
    public override string PreviewValue(string? value) => $"  값={value}";
    public override string PreviewFocus => "  포커스";
    public override string PreviewEnglish => "영어";
    public override string PreviewRestore => "클립보드 복원";
    public override string PreviewPasteHelp => "자동 붙여넣기를 켜면 쓸 수 있습니다.";
    public override string PreviewApply => "적용";
    public override string PreviewStartup => "자동 실행";
    public override string PreviewLogin => "로그인할 때 Carrij를 시작합니다.";
    public override string PreviewPaste => "자동 붙여넣기";
    public override string PreviewLanguage => "받아쓰기 언어";
    public override string PreviewLanguageHelp => "말할 언어를 고릅니다.";
    public override string PreviewHold => "누르고 있는 시간";
    public override string PreviewKey => "단축키";
    public override string PreviewKeyHelp => "받아쓰기를 시작할 키입니다.";
    public override string PreviewMic => "기본 마이크";
    public override string PreviewExternal => "외장 마이크";
    public override string PreviewCurrent => "현재 단축키";
    public override string PreviewServer => "받아쓸 곳을 고릅니다.";
    public override string PreviewPunctuation => "문장 부호";
    public override string PreviewLines => "자동 줄바꿈";
    public override string PreviewConnected => "서버에 연결했습니다.";
    public override string PreviewQuiet => "마이크 입력이 작습니다.";
    public override string PreviewOffline => "서버에 연결할 수 없습니다.";
    public override string PreviewInternal => "내장 마이크";
    public override string PreviewUsb => "USB 마이크";
}
