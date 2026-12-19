namespace Carrij;

public sealed partial class EnglishText
{
    public override string MacDenied => "Allow Carrij to use the microphone in System Settings → Privacy & Security → Microphone.";
    public override string MissingMic => "No microphone found.";
    public override string AlreadyRecording => "Already recording.";
    public override string MacMicError(string? error) => $"Can't open the microphone. {error}";
    public override string MicPrompt => "Allow microphone access, then try again.";
    public override string NotRecording => "Not recording.";
    public override string MicStopped => "Recording stopped.";
    public override string MicDisconnected => "Microphone disconnected.";
    public override string AudioQueueError(int status) => $"Can't open the microphone (AudioQueue {status}).";
    public override string HookStarted => "The shortcut is already registered.";
    public override string HookInstallFailed => "Couldn't register the shortcut.";
    public override string ClipboardFailed => "Can't open the clipboard";
    public override string Copied => "Copied to clipboard";
    public override string KeyHeld => "Key held down · Copied to clipboard";
    public override string CopiedMac => "Copied · Press ⌘V to paste";
    public override string Pasted => "Pasted";
    public override string NoPost => "No permission to send keystrokes · Copied · Press ⌘V to paste";
    public override string SecureInput => "Secure input is on · Copied · Press ⌘V to paste";
    public override string NoTarget => "No active window · Copied to clipboard";
    public override string Accessibility => "Accessibility";
    public override string AccessibilityHelp => "Detects your shortcut and pastes transcribed text";
    public override string Monitoring => "Input Monitoring";
    public override string MonitoringHelp => "Detects your shortcut. macOS reopens Carrij when you enable this.";
    public override string Override => "System & App Protection Overrides";
    public override string OverrideHelp => "Pastes transcribed text. Allow access to all apps.";
    public override string MissingPermissions(string? names) => $"Missing shortcut permissions: {names}";
    public override string ProcessFailed(string? file) => $"Couldn't start the process: {file}";
    public override string NotExecutable(string? file) => $"Not an executable: {file}";
    public override string CannotLaunch => "Couldn't start the server.";
    public override string ProcessErrno(string? file, int code) => $"Couldn't start the process: {file} (errno {code})";
    public override string Settings => "Settings";
    public override string Exit => "Exit";
    public override string AlreadyRunning => "Carrij is already running. Check the system tray.";
    public override string NoInput => "No microphone found. Check your input device in Windows sound settings.";
    public override string WinDenied => "Allow desktop apps to use your microphone in Windows Settings > Privacy & security > Microphone.";
    public override string MicBusy => "Another app has exclusive access to the microphone.";
    public override string MicError(string? error) => $"Can't open the microphone: {error}";
    public override string JobAssign => "Couldn't add the process to the Job Object.";
    public override string JobCreate => "Couldn't create a Job Object.";
    public override string JobSetup => "Couldn't configure the Job Object.";
    public override string PipeFailed => "Couldn't create a pipe.";
    public override string KeyboardFailed => "Couldn't install the keyboard hook.";
    public override string Elevated => "Administrator window · Copied to clipboard (Ctrl+V to paste)";
    public override string PasteBlocked => "Paste blocked · Copied to clipboard";
}
