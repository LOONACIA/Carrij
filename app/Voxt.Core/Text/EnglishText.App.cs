namespace Voxt;

public sealed partial class EnglishText
{
    public override string UpdateCheckFailed => "Couldn't check for updates";
    public override string UpdateDownloadFailed => "Couldn't download the update";
    public override string ShortcutError(string? error) => $"Invalid shortcut: {error}";
    public override string SaveWarning => "Couldn't save settings. Changes apply only this session.";
    public override string HookFailed => "Couldn't register the shortcut";
    public override string CheckSettings => "Check your settings file";
    public override string PermissionsRestart => "Restarting voxt to apply permissions";
    public override string RequestUpdate(string? name) => $"{(string.IsNullOrWhiteSpace(name) ? "Another PC" : name)} requested a server update";
    public override string CannotUpdate => "This copy of voxt wasn't installed with the installer and can't update here.";
    public override string UpdateBoth => "Open voxt Settings and select Update to update voxt and the server together.";
    public override string NewVersion(string? version) => $"voxt {version} is available";
    public override string UpdateNotice => "Open voxt Settings and select Update to download and restart.";
    public override string UpdateBlocked => "Can't update right now";
    public override string SettingsMenu => "Settings…";
    public override string QuitMenu => "Quit voxt";
    public override string AlreadyRunningMac => "voxt is already running. Look for it in the menu bar.";
}
