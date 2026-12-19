namespace Carrij;

public abstract partial class UiText
{
    public abstract string UpdatingServer { get; }
    public abstract string CommandRequired { get; }
    public abstract string UpdateCopied { get; }
    public abstract string Notified { get; }
    public abstract string RetryError(string? error);
    public abstract string ServerUpdateAvailable(string? version, string? current);
    public abstract string ServerAlsoOld(string? current);
    public abstract string ServerUpdateNotice(string? version);
    public abstract string ServerUpdateNoticeText { get; }
    public abstract string CopyCommand { get; }
    public abstract string NotifyServer { get; }
    public abstract string UpdateServer { get; }
    public abstract string CopyFailed { get; }
    public abstract string ServerCurrent { get; }
    public abstract string NoNewServer { get; }
    public abstract string RequestFailed(string? error);
    public abstract string NoReconnect { get; }
    public abstract string DownloadingUpdate(string? version, int percent);
    public abstract string UpdateReady(string? version);
    public abstract string UpdateAvailable(string? version, string? current);
    public abstract string Restart { get; }
    public abstract string Update { get; }
    public abstract string Unavailable(string? current);
    public abstract string CheckingUpdate(string? current);
    public abstract string UpToDate(string? current);
    public abstract string VersionAvailable(string? current, string? version);
    public abstract string VersionDownloading(string? current, string? version, int percent);
    public abstract string VersionReady(string? current, string? version);
    public abstract string CheckUpdate { get; }
    public abstract string ReleaseNotesLink { get; }
}
