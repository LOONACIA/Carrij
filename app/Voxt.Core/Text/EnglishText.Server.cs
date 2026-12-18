namespace Voxt;

public sealed partial class EnglishText
{
    public override string ServerStarting => "Starting server";
    public override string NoServer => "No transcription server selected";
    public override string RestartLimit(string? error) => $"The server kept stopping. Automatic restarts are off. {error}";
    public override string ServerManagementError(string? error) => $"Server management failed: {error}";
    public override string MissingServer(string? file) => $"Can't find {file}. Check for {ServerFolder}.";
    public override string LaunchFailed(string? error) => $"Couldn't start the server: {error}";
    public override string StartupExit(string? error) => $"The server stopped during startup. {error}";
    public override string NoPort => "The server didn't report its port.";
    public override string ModelLoading => "Loading model";
    public override string Ready => "Ready";
    public override string LoadFailed(string? error) => $"Couldn't load the model: {error}";
    public override string ModelDownloading(double doneGb, double totalGb, double percent) => $"Downloading model ({doneGb:0.0}/{totalGb:0.0}GB, {percent:0}%)";
    public override string ServerExited(int code, string? error) => $"Server exited (code {code}). {error}";
    public override string InvalidServerUrl(string? url) => $"Invalid server address: {url}";
    public override string RemoteConnecting => "Connecting to remote server";
    public override string RemoteServer => "Remote server";
    public override string NamedServer(string? name) => $"Server ({name})";
    public override string RemoteReady => "Ready (remote server)";
    public override string RemoteLoadFailed(string? error) => $"Couldn't load the remote model: {error}";
    public override string RemoteDownload(double doneGb, double totalGb) => $"Downloading model on remote server ({doneGb:0.0}/{totalGb:0.0}GB)";
    public override string RemoteLoading => "Loading remote model";
    public override string TokenRejected(string? server, string? error) => $"{server} rejected the token: {error}";
    public override string ConnectionRevoked(string? server) => $"{server} unpaired this device. Pair again under Speech recognition server in voxt Settings.";
    public override string ConnectionFailed(string? server, string? error) => $"Can't connect to {server}: {error}";
    public override string ServerMissing => "Can't find the server executable.";
    public override string DeleteExit(int code) => $"Couldn't delete the model (code {code})";
    public override string CommandFailed(int code) => $"Server command failed (code {code})";
    public override string PairUnsupported => "This server doesn't support pairing. Make sure it started with --remote.";
    public override string OldModelServer => "Update the server to switch or delete models.";
    public override string Timeout(double seconds) => $"Transcription timed out after {seconds:0} seconds.";
    public override string CannotConnect(string? error) => $"Can't connect to the server: {error}";
    public override string InvalidResponse => "Invalid server response.";
    public override string NoResponse => "The server timed out. Check the server and your network connection.";
    public override string Refused => "Connection refused. The server may be off or the port closed.";
    public override string HostMissing => "Can't find the server address.";
    public override string Unreachable => "No network route to the server.";
    public override string Reset => "The server closed the connection.";
    public override string NetworkError(string? code) => $"Network error ({code}).";
    public override string ResponseEnded => "The server disconnected during the response.";
    public override string HttpError(int status) => $"Server error ({status})";
}
