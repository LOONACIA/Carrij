namespace Carrij;

public abstract partial class UiText
{
    public abstract string UpdateCheckFailed { get; }
    public abstract string UpdateDownloadFailed { get; }
    public abstract string ShortcutError(string? error);
    public abstract string SaveWarning { get; }
    public abstract string HookFailed { get; }
    public abstract string CheckSettings { get; }
    public abstract string PermissionsRestart { get; }
    public abstract string RequestUpdate(string? name);
    public abstract string CannotUpdate { get; }
    public abstract string UpdateBoth { get; }
    public abstract string NewVersion(string? version);
    public abstract string UpdateNotice { get; }
    public abstract string UpdateBlocked { get; }
    public abstract string SettingsMenu { get; }
    public abstract string QuitMenu { get; }
    public abstract string AlreadyRunningMac { get; }
}
