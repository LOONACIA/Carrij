namespace Carrij;

public sealed partial class EnglishText
{
    public override string UpdatingServer => "Updating server · Reconnecting when done";
    public override string CommandRequired => "Copy the command and run it in Terminal on the Mac to update this server.";
    public override string UpdateCopied => "Command copied · Paste into Terminal on the Mac to update the server";
    public override string Notified => "Request sent · Updating Carrij on the server PC updates the server too";
    public override string RetryError(string? error) => $"{error} · Try again";
    public override string ServerUpdateAvailable(string? version, string? current) => $"Server version {version} available (current: {current})";
    public override string ServerAlsoOld(string? current) => $"The server ({current}) needs an update too. After Carrij updates, you can update it here";
    public override string ServerUpdateNotice(string? version) => $"Carrij server {version} is available";
    public override string ServerUpdateNoticeText => "Open Carrij Settings to update the server.";
    public override string CopyCommand => "Copy command";
    public override string NotifyServer => "Notify server PC";
    public override string UpdateServer => "Update server";
    public override string CopyFailed => "Couldn't copy to clipboard";
    public override string ServerCurrent => "Server up to date";
    public override string NoNewServer => "No newer release available";
    public override string RequestFailed(string? error) => $"Couldn't request an update: {error}";
    public override string NoReconnect => "Couldn't reconnect to the updated server. Check that it's running.";
    public override string DownloadingUpdate(string? version, int percent) => $"Downloading version {version} ({percent}%)";
    public override string UpdateReady(string? version) => $"Version {version} downloaded · Restart to apply";
    public override string UpdateAvailable(string? version, string? current) => $"Version {version} available (current: {current})";
    public override string Restart => "Restart";
    public override string Update => "Update";
    public override string Unavailable(string? current) => $"Carrij {current} · Use the Carrij installer to enable updates";
    public override string CheckingUpdate(string? current) => $"Carrij {current} · Checking for updates";
    public override string UpToDate(string? current) => $"Carrij {current} · Up to date";
    public override string VersionAvailable(string? current, string? version) => $"Carrij {current} · Version {version} available";
    public override string VersionDownloading(string? current, string? version, int percent) => $"Carrij {current} · Downloading {version} ({percent}%)";
    public override string VersionReady(string? current, string? version) => $"Carrij {current} · Downloaded {version}";
    public override string CheckUpdate => "Check for updates";
    public override string ReleaseNotesLink => "See all changes";
}
