namespace Carrij;

public sealed partial class EnglishText
{
    public override string EmptyShortcut => "Shortcut is empty.";
    public override string UnknownKey(string? key) => $"Unknown key: {key}";
    public override string OneKey => "Use only one non-modifier key.";
    public override string ShortcutRule(string? ctrl, string? win, string? alt) => $"Press two modifiers or a modifier and another key (for example, {ctrl}+{win} or {alt}+Caps Lock).";
    public override string EscapeReserved => "Esc cancels recording. Choose another key.";
    public override string Reserved(string? key, string? os) => $"{os} already uses {key}.";
    public override string NeedsModifier(string? ctrl, string? win, string? alt) => $"Hold {ctrl}, {win}, or {alt} with this key. Only F13–F24 work alone.";
    public override string ShiftOnly(string? shift, string? ctrl, string? win, string? alt) => $"Using only {shift} would block uppercase letters. Add {ctrl}, {win}, or {alt}.";
    public override string OtherKey => "Canceled by another key";
    public override string EscCancel => "Canceled with Esc";
    public override string InputConflict => "Alt+Shift switches input languages in Windows.";
    public override string NewShortcut => "Press a new shortcut";
    public override string AllowName(string? name) => $"Allow {name}";
    public override string HoldHelp => "Hold to talk, release to finish · Tap to start, then tap again to stop";
    public override string NoHook => "Shortcut unavailable · Select “Register again”";
    public override string Cancel => "Cancel";
    public override string Change => "Change";
    public override string RetryHook => "Register again";
    public override string ReopenHelp => $"If Carrij doesn't reopen, {ReopenApp}.";
    public override string CaptureTimeout => "Timed out. Shortcut unchanged.";
    public override string HookReady => "Shortcut registered. You can start dictating.";
    public override string RetryFailed(string? error) => $"Couldn't register the shortcut ({error}). Try restarting Carrij.";
    public override string CaptureCanceled => "Canceled.";
    public override string FinishDictation => "Finish dictating before changing the shortcut.";
    public override string CaptureHelp(string? ctrl, string? win, string? alt) => $"Press and release two modifiers ({ctrl}+{win}) or a modifier and a key ({alt}+Caps Lock) · Esc to cancel";
    public override string ShortcutChanged => "Use your new shortcut to start dictating.";
}
