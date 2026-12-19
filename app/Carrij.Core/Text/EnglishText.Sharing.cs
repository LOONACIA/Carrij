namespace Carrij;

public sealed partial class EnglishText
{
    public override string RemoveDevice => "Disconnect";
    public override string DisconnectName(string? name) => $"Disconnect {name}";
    public override string ApproveFirewall => "Select Yes at the administrator prompt to allow sharing through the firewall";
    public override string FirewallCanceled => "Sharing is off. Administrator approval was canceled.";
    public override string PublicNetwork(string? networks) => $"Other PCs can't connect on a public network ('{networks}'). Choose Private network in Windows Settings → Network & internet.";
    public override string ShareLocalOnly => $"Sharing requires a server running on {Device}";
    public override string ShareHelp => $"Other PCs on this network can transcribe on {Device}. Windows asks for administrator approval once to open the firewall.";
    public override string CodeFailed(string? error) => $"Couldn't create a code: {error}";
    public override string CodeName(string? code) => $"Pairing code {code}";
    public override string CodeHelp(string? name, int minutes) => $"On the other PC, select Remote server → Find → {name} → Connect and enter this code · {minutes} min left";
    public override string CodeExpired => "Code expired · Select Pair PC again";
    public override string Added(string? names) => $"Connected: {names}";
    public override string DeviceListFailed => "Couldn't check paired PCs";
    public override string LastSeen(DateTimeOffset date) => $"Last used {date:yyyy-MM-dd HH:mm}";
    public override string NeverUsed => "Never used";
    public override string NoDevices => "No paired PCs yet";
    public override string DeviceCount(int count) => $"Paired PCs: {count}";
    public override string DeviceRemoved(string? name) => $"Disconnected {name}";
    public override string DisconnectFailed(string? error) => $"Couldn't disconnect: {error}";
}
