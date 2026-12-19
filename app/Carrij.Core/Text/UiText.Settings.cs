namespace Carrij;

public abstract partial class UiText
{
    public abstract string InvalidRoot { get; }
    public abstract string SettingsCreateFailed(string? error);
    public abstract string SettingsInvalid(string? error);
    public abstract string SettingsFormat(string? error);
    public abstract string SettingsWriteFailed(string? error);
    public abstract string UnsupportedFormat(string? format);
    public abstract string ServerRestartBlocked { get; }
    public abstract string FinishRecording { get; }
    public abstract string AutostartOff { get; }
    public abstract string AutostartFailed { get; }
    public abstract string AutostartRead(string? error);
    public abstract string OtherPath { get; }
    public abstract string DisabledStartup { get; }
    public abstract string Minutes(double value);
    public abstract string Seconds(double value);
    public abstract string Off { get; }
    public abstract string ShortSeconds(double value);
    public abstract string RestoreHelp { get; }
    public abstract string RestorePaused { get; }
    public abstract string NeedsPaste { get; }
    public abstract string PasteRequired { get; }
    public abstract string RestoreRequired { get; }
    public abstract string IncreaseDelay { get; }
    public abstract string ShortHelp { get; }
    public abstract string AutoOnly { get; }
    public abstract string ShortDisabled { get; }
    public abstract string ShortBelowMin { get; }
    public abstract string ErrorName(string? message);
    public abstract string WarningName(string? message);
    public abstract string Expand(string? header);
    public abstract string RangeOnly { get; }
    public abstract string DefaultMicrophone { get; }
    public abstract string AutostartEnabled { get; }
    public abstract string AutostartHeader { get; }
    public abstract string AutostartDescription { get; }
    public abstract string ThisDevice { get; }
    public abstract string UnknownDevice { get; }
    public abstract string DisplayLanguage { get; }
    public abstract string SystemLanguage { get; }
    public abstract string KoreanNative { get; }
    public abstract string RestartHint { get; }
    public abstract string RestartNow { get; }
    public abstract string RestartBlocked { get; }
    public abstract string RestartFailed(string? error);
    public abstract string ModelName(string? model);
    public abstract string PairInstructions(string? command);
    public abstract string MacInstructions(string? command);
    public abstract string ShareInstructions(string? name, int count);
}
