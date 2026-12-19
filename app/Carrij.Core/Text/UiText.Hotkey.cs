namespace Carrij;

public abstract partial class UiText
{
    public abstract string EmptyShortcut { get; }
    public abstract string UnknownKey(string? key);
    public abstract string OneKey { get; }
    public abstract string ShortcutRule(string? ctrl, string? win, string? alt);
    public abstract string EscapeReserved { get; }
    public abstract string Reserved(string? key, string? os);
    public abstract string NeedsModifier(string? ctrl, string? win, string? alt);
    public abstract string ShiftOnly(string? shift, string? ctrl, string? win, string? alt);
    public abstract string OtherKey { get; }
    public abstract string EscCancel { get; }
    public abstract string InputConflict { get; }
    public abstract string NewShortcut { get; }
    public abstract string AllowName(string? name);
    public abstract string HoldHelp { get; }
    public abstract string NoHook { get; }
    public abstract string Cancel { get; }
    public abstract string Change { get; }
    public abstract string RetryHook { get; }
    public abstract string ReopenHelp { get; }
    public abstract string CaptureTimeout { get; }
    public abstract string HookReady { get; }
    public abstract string RetryFailed(string? error);
    public abstract string CaptureCanceled { get; }
    public abstract string FinishDictation { get; }
    public abstract string CaptureHelp(string? ctrl, string? win, string? alt);
    public abstract string ShortcutChanged { get; }
}
