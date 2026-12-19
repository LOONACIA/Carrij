namespace Carrij;

public sealed partial class EnglishText
{
    public override string PreviewDefault => "Recording with default microphone";
    public override string PreviewDisconnected => "Selected microphone disconnected";
    public override string PreviewServerError => "Can't connect to server · Try speaking again";
    public override string PreviewShortcut => "Shortcuts are unavailable in preview";
    public override string PreviewInstance => "Mac mini._carrij._tcp.local";
    public override string PreviewMac => "Mac mini";
    public override string PreviewExit => "Server exited (code 1). Model download failed: Network unreachable";
    public override string PreviewLoad => "Couldn't load the model: Not enough disk space";
    public override string PreviewLaptop => "Laptop";
    public override string PreviewPC => "Living room PC";
    public override string PreviewWifi => "Cafe Wi-Fi";
    public override string PreviewHelpLabel(string? value) => $"  Help={value}";
    public override string PreviewValue(string? value) => $"  Value={value}";
    public override string PreviewFocus => "  Focus";
    public override string PreviewEnglish => "English";
    public override string PreviewRestore => "Restore clipboard";
    public override string PreviewPasteHelp => "Enable Paste automatically to use this.";
    public override string PreviewApply => "Apply";
    public override string PreviewStartup => AutostartHeader;
    public override string PreviewLogin => AutostartDescription;
    public override string PreviewPaste => "Paste automatically";
    public override string PreviewLanguage => "Dictation language";
    public override string PreviewLanguageHelp => "Choose the language you speak.";
    public override string PreviewHold => "Hold threshold";
    public override string PreviewKey => "Shortcut";
    public override string PreviewKeyHelp => "Starts dictation.";
    public override string PreviewMic => "Default microphone";
    public override string PreviewExternal => "External microphone";
    public override string PreviewCurrent => "Current shortcut";
    public override string PreviewServer => "Choose where to transcribe.";
    public override string PreviewPunctuation => "Punctuation";
    public override string PreviewLines => "Automatic line breaks";
    public override string PreviewConnected => "Connected to the server.";
    public override string PreviewQuiet => "Microphone input is low.";
    public override string PreviewOffline => "Can't connect to the server.";
    public override string PreviewInternal => "Built-in microphone";
    public override string PreviewUsb => "USB microphone";
}
