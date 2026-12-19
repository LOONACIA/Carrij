namespace Carrij;

public abstract partial class UiText
{
    public abstract string MacDenied { get; }
    public abstract string MissingMic { get; }
    public abstract string AlreadyRecording { get; }
    public abstract string MacMicError(string? error);
    public abstract string MicPrompt { get; }
    public abstract string NotRecording { get; }
    public abstract string MicStopped { get; }
    public abstract string MicDisconnected { get; }
    public abstract string AudioQueueError(int status);
    public abstract string HookStarted { get; }
    public abstract string HookInstallFailed { get; }
    public abstract string ClipboardFailed { get; }
    public abstract string Copied { get; }
    public abstract string KeyHeld { get; }
    public abstract string CopiedMac { get; }
    public abstract string Pasted { get; }
    public abstract string NoPost { get; }
    public abstract string SecureInput { get; }
    public abstract string NoTarget { get; }
    public abstract string Accessibility { get; }
    public abstract string AccessibilityHelp { get; }
    public abstract string Monitoring { get; }
    public abstract string MonitoringHelp { get; }
    public abstract string Override { get; }
    public abstract string OverrideHelp { get; }
    public abstract string MissingPermissions(string? names);
    public abstract string ProcessFailed(string? file);
    public abstract string NotExecutable(string? file);
    public abstract string CannotLaunch { get; }
    public abstract string ProcessErrno(string? file, int code);
    public abstract string Settings { get; }
    public abstract string Exit { get; }
    public abstract string AlreadyRunning { get; }
    public abstract string NoInput { get; }
    public abstract string WinDenied { get; }
    public abstract string MicBusy { get; }
    public abstract string MicError(string? error);
    public abstract string JobAssign { get; }
    public abstract string JobCreate { get; }
    public abstract string JobSetup { get; }
    public abstract string PipeFailed { get; }
    public abstract string KeyboardFailed { get; }
    public abstract string Elevated { get; }
    public abstract string PasteBlocked { get; }
}
