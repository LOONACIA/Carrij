namespace Carrij;

public sealed partial class KoreanText
{
    public override string EmptyShortcut => "단축키가 비어 있습니다.";
    public override string UnknownKey(string? key) => $"알 수 없는 키 이름: {key}";
    public override string OneKey => "보조키가 아닌 키는 하나만 쓸 수 있습니다.";
    public override string ShortcutRule(string? ctrl, string? win, string? alt) => $"보조키를 두 개 이상 함께 누르거나, 보조키와 다른 키 하나를 함께 눌러 주세요 (예: {ctrl}+{win}, {alt}+Caps Lock).";
    public override string EscapeReserved => "Esc는 녹음 취소 키라 쓸 수 없습니다.";
    public override string Reserved(string? key, string? os) => $"{key}는 {os}가 쓰는 단축키라 쓸 수 없습니다.";
    public override string NeedsModifier(string? ctrl, string? win, string? alt) => $"이 키는 {ctrl}·{win}·{alt} 중 하나 이상과 함께 눌러 주세요 (단독으로는 F13~F24만 쓸 수 있습니다).";
    public override string ShiftOnly(string? shift, string? ctrl, string? win, string? alt) => $"{shift}만 붙이면 대문자 입력이 막힙니다. {ctrl}·{win}·{alt} 중 하나 이상과 함께 눌러 주세요.";
    public override string OtherKey => "다른 키를 눌러 취소됨";
    public override string EscCancel => "Esc로 취소됨";
    public override string InputConflict => "Alt+Shift는 Windows의 입력 언어 전환 단축키와 겹칩니다.";
    public override string NewShortcut => "새 조합을 누르세요";
    public override string AllowName(string? name) => $"{name} 허용하기";
    public override string HoldHelp => "누른 채 말하고 떼면 끝 · 짧게 눌렀다 떼면 다시 누를 때까지 받아쓰기";
    public override string NoHook => "단축키가 등록되지 않아 받아쓸 수 없습니다 · '다시 등록'을 눌러 보세요";
    public override string Cancel => "취소";
    public override string Change => "바꾸기";
    public override string RetryHook => "다시 등록";
    public override string ReopenHelp => $"Carrij가 다시 열리지 않으면 {ReopenApp}.";
    public override string CaptureTimeout => "시간이 지나 입력을 취소했습니다.";
    public override string HookReady => "단축키를 다시 등록했습니다. 이제 받아쓰기를 시작할 수 있습니다.";
    public override string RetryFailed(string? error) => $"다시 등록하지 못했습니다 ({error}). 계속되면 Carrij를 다시 시작해 보세요.";
    public override string CaptureCanceled => "취소했습니다.";
    public override string FinishDictation => "받아쓰는 중에는 바꿀 수 없습니다. 끝난 뒤 다시 눌러 주세요.";
    public override string CaptureHelp(string? ctrl, string? win, string? alt) => $"보조키 두 개({ctrl}+{win} 등)나 보조키+키 하나({alt}+Caps Lock 등)를 누르고 떼세요 · Esc 취소";
    public override string ShortcutChanged => "바꿨습니다. 지금부터 이 조합으로 받아쓰기를 시작합니다.";
}
