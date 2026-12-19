using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Carrij.Presentation;

public sealed partial class UpdateViewModel(Updater? updater, Action applyUpdate, Action checkUpdate,
    string fallbackVersion, IShell? shell = null, Func<string?>? remoteServerVersion = null) : ObservableObject
{
    /// <summary>
    /// 원격 서버가 이 앱과 같은 버전이라 서버 카드는 아직 없지만 새 버전보다는 예전: 앱을 업데이트하면 이어서 서버 카드가 나온다고 알린다.
    /// 서버가 이 앱보다도 예전이면 서버 카드가 이미 떠 있어 알리지 않는다.
    /// </summary>
    [ObservableProperty] private string? _serverAlsoOld;
    /// <summary>새 버전의 릴리스 노트 요약 (맨 위 카드).</summary>
    [ObservableProperty] private IReadOnlyList<string> _notes = [];
    [ObservableProperty] private bool _notesVisible;
    [ObservableProperty] private bool _notesLinkVisible;
    [ObservableProperty] private bool _noticeVisible;
    [ObservableProperty] private string _noticeText = "";
    [ObservableProperty] private string _buttonText = "";
    [ObservableProperty] private bool _buttonEnabled;
    [ObservableProperty] private string _versionDescription = "";
    [ObservableProperty] private string _versionButtonText = "";
    [ObservableProperty] private bool _versionButtonEnabled;

    [RelayCommand]
    private void ApplyUpdate() => applyUpdate();

    [RelayCommand]
    private void OpenNotes()
    {
        if (updater?.NotesUrl is { } url) shell?.Open(url);
    }

    [RelayCommand]
    private void Version()
    {
        if (updater?.Phase is UpdatePhase.Available or UpdatePhase.Ready) applyUpdate();
        else checkUpdate();
    }

    public void Refresh()
    {
        var u = updater;
        var phase = u?.Phase ?? UpdatePhase.Unavailable;
        string current = u?.CurrentVersion ?? fallbackVersion;

        // 맨 위 카드: 새 버전이 있을 때만
        bool notice = phase is UpdatePhase.Available or UpdatePhase.Downloading or UpdatePhase.Ready || phase == UpdatePhase.Failed && u?.NewVersion is not null;
        NoticeVisible = notice;
        NoticeText = phase switch
        {
            UpdatePhase.Downloading => UiText.Current.DownloadingUpdate(u!.NewVersion, u.Percent),
            UpdatePhase.Ready => UiText.Current.UpdateReady(u!.NewVersion),
            UpdatePhase.Failed => UiText.Current.RetryError(u!.Error),
            _ => UiText.Current.UpdateAvailable(u?.NewVersion, current),
        };
        Notes = notice ? u!.Notes : [];
        NotesVisible = Notes.Count > 0;
        ServerAlsoOld = notice && remoteServerVersion?.Invoke() is { } server && Client.ServerVersion.IsOlder(server, u!.NewVersion)
            && !Client.ServerVersion.IsOlder(server, current)
            ? UiText.Current.ServerAlsoOld(Client.ServerVersion.Display(server)) : null;
        NotesLinkVisible = notice && shell is not null && u!.NotesUrl is not null;
        ButtonText = phase == UpdatePhase.Ready ? UiText.Current.Restart : UiText.Current.Update;
        ButtonEnabled = phase != UpdatePhase.Downloading;

        // 고급의 버전 줄
        VersionDescription = phase switch
        {
            UpdatePhase.Unavailable => UiText.Current.Unavailable(current),
            UpdatePhase.Checking => UiText.Current.CheckingUpdate(current),
            UpdatePhase.UpToDate => UiText.Current.UpToDate(current),
            UpdatePhase.Available => UiText.Current.VersionAvailable(current, u!.NewVersion),
            UpdatePhase.Downloading => UiText.Current.VersionDownloading(current, u!.NewVersion, u.Percent),
            UpdatePhase.Ready => UiText.Current.VersionReady(current, u!.NewVersion),
            UpdatePhase.Failed => $"Carrij {current} · {u!.Error}",
            _ => $"Carrij {current}",
        };
        VersionButtonText = phase switch
        {
            UpdatePhase.Available or UpdatePhase.Downloading => UiText.Current.Update,
            UpdatePhase.Ready => UiText.Current.Restart,
            _ => UiText.Current.CheckUpdate,
        };
        VersionButtonEnabled = phase is not (UpdatePhase.Unavailable or UpdatePhase.Checking or UpdatePhase.Downloading);
    }
}
