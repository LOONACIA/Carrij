namespace Carrij;

public abstract partial class UiText
{
    public abstract string Model { get; }
    public abstract string Language { get; }
    public abstract string Mode { get; }
    public abstract string Behavior { get; }
    public abstract string AutoPaste { get; }
    public abstract string PasteHelp { get; }
    public abstract string Restore { get; }
    public abstract string More { get; }
    public abstract string FineTune { get; }
    public abstract string TuneHelp { get; }
    public abstract string HoldTime { get; }
    public abstract string HoldTimeHelp { get; }
    public abstract string MaxLength { get; }
    public abstract string MaxLengthHelp { get; }
    public abstract string MinLength { get; }
    public abstract string MinLengthHelp { get; }
    public abstract string ShortThreshold { get; }
    public abstract string ShortLanguage { get; }
    public abstract string RestoreDelay { get; }
    public abstract string Advanced { get; }
    public abstract string AdvancedHelp { get; }
    public abstract string Troubleshoot { get; }
    public abstract string ComputeDevice { get; }
    public abstract string Cpu { get; }
    public abstract string DeviceAutoHelp { get; }
    public abstract string DeviceCpuHelp { get; }
    public abstract string DeviceRemoteHelp { get; }
    public abstract string TroubleshootHelp { get; }
    public abstract string RestartServer { get; }
    public abstract string LogFolder { get; }
    public abstract string Refresh { get; }
    public abstract string Version { get; }
    public abstract string OtherSettings { get; }
    public abstract string SettingsHelp { get; }
    public abstract string OpenSettings { get; }
    public abstract string On { get; }
    public abstract string Decrease { get; }
    public abstract string Increase { get; }
}
