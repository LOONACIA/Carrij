namespace Carrij;

public abstract partial class UiText
{
    public abstract string InUse { get; }
    public abstract string ConfirmDelete { get; }
    public abstract string Delete { get; }
    public abstract string CannotDelete(string? name);
    public abstract string DeleteName(string? name);
    public abstract string InstalledModels { get; }
    public abstract string ModelsOn(string? server);
    public abstract string LocalModels { get; }
    public abstract string Checking { get; }
    public abstract string ModelsUnavailable { get; }
    public abstract string CheckFailed(string? error);
    public abstract string NoModels { get; }
    public abstract string ModelCount(int count, string? size);
    public abstract string CurrentModel(string? size);
    public abstract string Deleting(string? model);
    public abstract string DeleteFailed(string? error);
    public abstract string Waiting(int minutes);
    public abstract string CommandCopied { get; }
    public abstract string CopyManually { get; }
    public abstract string CurrentMic(string? label, string? name);
    public abstract string DisconnectedMic(string? name);
    public abstract string MicFallback(string? name);
    public abstract string Stop { get; }
    public abstract string Test { get; }
    public abstract string TestFallback(string? name);
    public abstract string TestMic(string? name);
    public abstract string LocalModelName { get; }
    public abstract string InstallHelp { get; }
    public abstract string InstallCopied { get; }
    public abstract string PairHelp { get; }
    public abstract string RestartHelp { get; }
    public abstract string Download { get; }
    public abstract string StatusName(string? status);
    public abstract string LocalPending { get; }
    public abstract string PickServer { get; }
    public abstract string PendingSwitch { get; }
    public abstract string NotChosen { get; }
    public abstract string LocalActive { get; }
    public abstract string Connected { get; }
    public abstract string Offline { get; }
    public abstract string Connecting { get; }
    public abstract string StopBlocked { get; }
    public abstract string Accurate { get; }
    public abstract string Fast { get; }
    public abstract string CheckingSize(string? description);
    public abstract string AlreadyDownloaded(string? description);
    public abstract string DownloadSize(string? description, double size);
    public abstract string SizePending { get; }
    public abstract string SizeUnknown { get; }
    public abstract string LocalReady(string? model);
    public abstract string LocalDownload(string? model, string? size);
    public abstract string Start { get; }
}
