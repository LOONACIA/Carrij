namespace Voxt;

public abstract partial class UiText
{
    public abstract string ServerStarting { get; }
    public abstract string NoServer { get; }
    public abstract string RestartLimit(string? error);
    public abstract string ServerManagementError(string? error);
    public abstract string MissingServer(string? file);
    public abstract string LaunchFailed(string? error);
    public abstract string StartupExit(string? error);
    public abstract string NoPort { get; }
    public abstract string ModelLoading { get; }
    public abstract string Ready { get; }
    public abstract string LoadFailed(string? error);
    public abstract string ModelDownloading(double doneGb, double totalGb, double percent);
    public abstract string ServerExited(int code, string? error);
    public abstract string InvalidServerUrl(string? url);
    public abstract string RemoteConnecting { get; }
    public abstract string RemoteServer { get; }
    public abstract string NamedServer(string? name);
    public abstract string RemoteReady { get; }
    public abstract string RemoteLoadFailed(string? error);
    public abstract string RemoteDownload(double doneGb, double totalGb);
    public abstract string RemoteLoading { get; }
    public abstract string TokenRejected(string? server, string? error);
    public abstract string ConnectionRevoked(string? server);
    public abstract string ConnectionFailed(string? server, string? error);
    public abstract string ServerMissing { get; }
    public abstract string DeleteExit(int code);
    public abstract string CommandFailed(int code);
    public abstract string PairUnsupported { get; }
    public abstract string OldModelServer { get; }
    public abstract string Timeout(double seconds);
    public abstract string CannotConnect(string? error);
    public abstract string InvalidResponse { get; }
    public abstract string NoResponse { get; }
    public abstract string Refused { get; }
    public abstract string HostMissing { get; }
    public abstract string Unreachable { get; }
    public abstract string Reset { get; }
    public abstract string NetworkError(string? code);
    public abstract string ResponseEnded { get; }
    public abstract string HttpError(int status);
}
