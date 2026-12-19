namespace Carrij;

public sealed partial class EnglishText
{
    public override string ChooseTitle => "Where should Carrij transcribe?";
    public override string ChooseHelp => "Choose where to run the speech recognition model. You can change this in Carrij Settings.";
    public override string ConnectServer => "Connect to a Carrij server";
    public override string Later => "Later";
    public override string LaterHelp => "Close without choosing. Dictation will be unavailable.";
    public override string ChooseModel => "Which model should Carrij use?";
    public override string ModelHelp => "Download once before dictating. You can switch or delete models later in Carrij Settings.";
    public override string Back => "Back";
    public override string SettingsTitle => "Carrij Settings";
    public override string Close => "Close";
    public override string Minimize => "Minimize";
    public override string ChangeServerHelp => "Select to change the speech recognition server";
    public override string ChangeServer => "Change speech recognition server";
    public override string StopDownload => "Stop download";
    public override string StopDownloadHelp => "Stop downloading and resume from here next time";
    public override string SkipDownload => "You can skip this download if you use a remote server.";
    public override string Retry => "Retry";
    public override string RetryHelp => "Restart the server and resume any unfinished download";
    public override string UpdateHelp => "Download the new version and restart Carrij";
    public override string ServerUpdateHelp => "Download the new version and restart the remote server";
    public override string DictationShortcut => "Dictation shortcut";
    public override string PermissionsNeeded => "Allow access to use your shortcut";
    public override string Allow => "Allow";
    public override string Microphone => "Microphone";
    public override string MicLevel => "Show microphone level";
    public override string Dictation => "Dictation";
}
