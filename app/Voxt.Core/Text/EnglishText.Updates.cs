namespace Voxt;

public sealed partial class EnglishText
{
    public override string Versions(string? server, string? app) => $" (server {server} · app {app})";
    public override string UpdatingServer => "Updating server · Reconnecting when done";
    public override string CommandRequired => "Copy the command and run it in Terminal on the Mac to update this server.";
    public override string UpdateCopied => "Command copied · Paste into Terminal on the Mac to update the server";
    public override string UpdateManually(string? versions) => $"Server update available{versions} · Update on the server computer";
    public override string Notified => "Request sent · Updating voxt on the server PC updates the server too";
    public override string RetryError(string? error) => $"{error} · Try again";
    public override string ServerUpdate(string? versions) => $"Server update available{versions}";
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
    public override string Unavailable(string? current) => $"voxt {current} · Use the voxt installer to enable updates";
    public override string CheckingUpdate(string? current) => $"voxt {current} · Checking for updates";
    public override string UpToDate(string? current) => $"voxt {current} · Up to date";
    public override string VersionAvailable(string? current, string? version) => $"voxt {current} · Version {version} available";
    public override string VersionDownloading(string? current, string? version, int percent) => $"voxt {current} · Downloading {version} ({percent}%)";
    public override string VersionReady(string? current, string? version) => $"voxt {current} · Downloaded {version}";
    public override string CheckUpdate => "Check for updates";
}
