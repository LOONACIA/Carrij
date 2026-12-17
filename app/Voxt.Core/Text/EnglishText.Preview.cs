namespace Voxt;

public sealed partial class EnglishText
{
    public override string PreviewDefault => "Recording with default mic";
    public override string PreviewDisconnected => "Selected mic disconnected";
    public override string PreviewServerError => "Can't connect to server · Try speaking again";
    public override string PreviewShortcut => "Shortcuts are unavailable in preview";
    public override string PreviewInstance => "Mac mini._voxt._tcp.local";
    public override string PreviewMac => "Mac mini";
    public override string PreviewExit => "Server exited (code 1). Model download failed: Network unreachable";
    public override string PreviewLoad => "Couldn't load the model: Not enough disk space";
    public override string PreviewLaptop => "Laptop";
    public override string PreviewPC => "Living room PC";
    public override string PreviewWifi => "Cafe Wi-Fi";
    public override string PreviewHelpLabel(string? value) => $"  Help={value}";
    public override string PreviewValue(string? value) => $"  Value={value}";
    public override string PreviewFocus => " Focus";
    public override string PreviewEnglish => "English";
    public override string PreviewRestore => "Restore clipboard";
    public override string PreviewPasteHelp => "Enable automatic pasting to use this.";
    public override string PreviewApply => "Apply";
    public override string PreviewStartup => "Automatic startup";
    public override string PreviewLogin => "Start voxt at login.";
    public override string PreviewPaste => "Automatic pasting";
    public override string PreviewLanguage => "Dictation language";
    public override string PreviewLanguageHelp => "Choose the language you speak.";
    public override string PreviewHold => "Hold time";
    public override string PreviewKey => "Shortcut";
    public override string PreviewKeyHelp => "Starts dictation.";
    public override string PreviewMic => "Default mic";
    public override string PreviewExternal => "External mic";
    public override string PreviewCurrent => "Current shortcut";
    public override string PreviewServer => "Choose where to transcribe.";
    public override string PreviewPunctuation => "Punctuation";
    public override string PreviewLines => "Automatic line breaks";
    public override string PreviewConnected => "Connected to the server.";
    public override string PreviewQuiet => "Microphone input is low.";
    public override string PreviewOffline => "Can't connect to the server.";
    public override string PreviewInternal => "Built-in mic";
    public override string PreviewUsb => "USB mic";
}
