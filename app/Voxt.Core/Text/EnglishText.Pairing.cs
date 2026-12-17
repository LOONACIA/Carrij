namespace Voxt;

public sealed partial class EnglishText
{
    public override string PairTitle(string? name) => $"Connect to {name}";
    public override string PairLead(string? name) => $"On {name}, open voxt settings → Share on this network → Pair PC. Enter the six digits below:";
    public override string MaybeMac => "On a Mac server, paste this command into Terminal to connect automatically.";
    public override string MacCommand => "Paste this command into Terminal on your Mac to connect automatically.";
    public override string Pairing => "Pairing…";
    public override string LocalTitle => $"On {Device}";
    public override string LocalDescription => $"Download and run the model on {Device}. Choose a model next.";
    public override string RemoteDescription => $"Connect to a voxt server on {Device} or your network, or install a new one. The server runs the model.";
    public override string Recommended => $"Recommended for {Device}";
    public override string Find => "Find";
    public override string AlreadyHosting(string? name) => $"{ThisDevice} already runs a voxt server (‘{name}’). Select it in the list to avoid loading the same model twice.";
    public override string SearchNetworkError => "Network error. Enter the server address below.";
    public override string SearchError => "Search failed";
    public override string Found(int count) => $"Found {count}";
    public override string NotFound => "None found";
    public override string Searching => "Searching…";
    public override string FindAgain => "Search again";
    public override string SearchProgress(int count) => $"{count} found · Searching…";
    public override string SearchCount(int count) => $"{count} found";
    public override string Looking => "Looking for voxt servers on this network.";
    public override string NoResults => $"No servers found. Make sure the server is on and connected to the same router as {Device}.";
    public override string FindHelp => "Select Find to look for voxt servers on this network.";
    public override string Connect => "Connect";
    public override string Repair => "Pair again";
    public override string ConfirmDisconnect => "Confirm";
    public override string Disconnect => "Disconnect";
    public override string Unpaired(string? name) => $"Disconnected from {name}. Select the server and pair again to reconnect.";
    public override string UnpairedOld(string? name) => $"Removed {name} from {Device}. The older server still lists this device. Run pair --remove on the Mac.";
    public override string UnpairedOffline(string? name) => $"Couldn't reach {name}. Removed it from {Device} only. Run pair --remove on the Mac to remove this device.";
    public override string Disconnected => "Disconnected";
    public override string PreviousServer => "Previous server";
    public override string Reconnecting(string? name) => $"Reconnecting to {name}…";
    public override string NeedPairing => $"The server unpaired {Device}. Pair again to reconnect.";
    public override string BadAddress => "Invalid address";
}
