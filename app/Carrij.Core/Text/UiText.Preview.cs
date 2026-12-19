namespace Carrij;

public abstract partial class UiText
{
    public abstract string PreviewDefault { get; }
    public abstract string PreviewDisconnected { get; }
    public abstract string PreviewServerError { get; }
    public abstract string PreviewShortcut { get; }
    public abstract string PreviewInstance { get; }
    public abstract string PreviewMac { get; }
    public abstract string PreviewExit { get; }
    public abstract string PreviewLoad { get; }
    public abstract string PreviewLaptop { get; }
    public abstract string PreviewPC { get; }
    public abstract string PreviewWifi { get; }
    public abstract string PreviewHelpLabel(string? value);
    public abstract string PreviewValue(string? value);
    public abstract string PreviewFocus { get; }
    public abstract string PreviewEnglish { get; }
    public abstract string PreviewRestore { get; }
    public abstract string PreviewPasteHelp { get; }
    public abstract string PreviewApply { get; }
    public abstract string PreviewStartup { get; }
    public abstract string PreviewLogin { get; }
    public abstract string PreviewPaste { get; }
    public abstract string PreviewLanguage { get; }
    public abstract string PreviewLanguageHelp { get; }
    public abstract string PreviewHold { get; }
    public abstract string PreviewKey { get; }
    public abstract string PreviewKeyHelp { get; }
    public abstract string PreviewMic { get; }
    public abstract string PreviewExternal { get; }
    public abstract string PreviewCurrent { get; }
    public abstract string PreviewServer { get; }
    public abstract string PreviewPunctuation { get; }
    public abstract string PreviewLines { get; }
    public abstract string PreviewConnected { get; }
    public abstract string PreviewQuiet { get; }
    public abstract string PreviewOffline { get; }
    public abstract string PreviewInternal { get; }
    public abstract string PreviewUsb { get; }
}
