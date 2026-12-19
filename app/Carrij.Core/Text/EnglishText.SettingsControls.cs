namespace Carrij;

public sealed partial class EnglishText
{
    public override string Model => "Model";
    public override string Language => "Language";
    public override string Mode => "Dictation mode";
    public override string Behavior => "Behavior";
    public override string AutoPaste => "Paste automatically";
    public override string PasteHelp => "Turn off to copy to the clipboard only";
    public override string Restore => "Restore clipboard";
    public override string More => "More";
    public override string FineTune => "Fine-tuning";
    public override string TuneHelp => "Hold threshold, recording length, short clips, clipboard delay";
    public override string HoldTime => "Hold threshold";
    public override string HoldTimeHelp => "A shorter press starts dictation until you press again";
    public override string MaxLength => "Maximum recording length";
    public override string MaxLengthHelp => "Stop and transcribe at this length";
    public override string MinLength => "Minimum recording length";
    public override string MinLengthHelp => "Discard shorter recordings as accidental presses";
    public override string ShortThreshold => "Short clip threshold";
    public override string ShortLanguage => "Short clip language";
    public override string RestoreDelay => "Delay before restoring clipboard";
    public override string Advanced => "Advanced";
    public override string AdvancedHelp => "Troubleshooting, device, display language, delete downloaded models, version, settings.json";
    public override string ComputeDevice => "Run on";
    public override string Cpu => "CPU";
    public override string DeviceAutoHelp => "Uses the GPU if there is a usable one, otherwise the CPU. Switching downloads the model files for that device.";
    public override string DeviceCpuHelp => "Always uses the CPU. Choose this if integrated graphics is slower than the CPU. Switching downloads the model files for that device.";
    public override string DeviceRemoteHelp => "While you use a remote server, that server decides.";
    public override string Troubleshoot => "Troubleshooting";
    public override string TroubleshootHelp => "If dictation stops, restart the server or check the logs";
    public override string RestartServer => "Restart server";
    public override string LogFolder => "Log folder";
    public override string Refresh => "Refresh";
    public override string Version => "Version";
    public override string OtherSettings => "Other settings";
    public override string SettingsHelp => "Edit the settings file to change the server folder, thread count, timeouts, and more";
    public override string OpenSettings => "Open settings.json";
    public override string On => "On";
    public override string Decrease => "Decrease";
    public override string Increase => "Increase";
}
