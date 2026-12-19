namespace Carrij;

public abstract partial class UiText
{
    public abstract string RemoveDevice { get; }
    public abstract string DisconnectName(string? name);
    public abstract string ApproveFirewall { get; }
    public abstract string FirewallCanceled { get; }
    public abstract string PublicNetwork(string? networks);
    public abstract string ShareLocalOnly { get; }
    public abstract string ShareHelp { get; }
    public abstract string CodeFailed(string? error);
    public abstract string CodeName(string? code);
    public abstract string CodeHelp(string? name, int minutes);
    public abstract string CodeExpired { get; }
    public abstract string Added(string? names);
    public abstract string DeviceListFailed { get; }
    public abstract string LastSeen(DateTimeOffset date);
    public abstract string NeverUsed { get; }
    public abstract string NoDevices { get; }
    public abstract string DeviceCount(int count);
    public abstract string DeviceRemoved(string? name);
    public abstract string DisconnectFailed(string? error);
}
