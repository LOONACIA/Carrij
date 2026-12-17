namespace Voxt;

public abstract partial class UiText
{
    public abstract string PairTitle(string? name);
    public abstract string PairLead(string? name);
    public abstract string MaybeMac { get; }
    public abstract string MacCommand { get; }
    public abstract string Pairing { get; }
    public abstract string LocalTitle { get; }
    public abstract string LocalDescription { get; }
    public abstract string RemoteDescription { get; }
    public abstract string Recommended { get; }
    public abstract string Find { get; }
    public abstract string AlreadyHosting(string? name);
    public abstract string SearchNetworkError { get; }
    public abstract string SearchError { get; }
    public abstract string Found(int count);
    public abstract string NotFound { get; }
    public abstract string Searching { get; }
    public abstract string FindAgain { get; }
    public abstract string SearchProgress(int count);
    public abstract string SearchCount(int count);
    public abstract string Looking { get; }
    public abstract string NoResults { get; }
    public abstract string FindHelp { get; }
    public abstract string Connect { get; }
    public abstract string Repair { get; }
    public abstract string ConfirmDisconnect { get; }
    public abstract string Disconnect { get; }
    public abstract string Unpaired(string? name);
    public abstract string UnpairedOld(string? name);
    public abstract string UnpairedOffline(string? name);
    public abstract string Disconnected { get; }
    public abstract string PreviousServer { get; }
    public abstract string Reconnecting(string? name);
    public abstract string NeedPairing { get; }
    public abstract string BadAddress { get; }
}
