using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Voxt.Presentation;

public sealed partial class UpdateViewModel(Updater? updater, Action applyUpdate, Action checkUpdate,
    string fallbackVersion, IShell? shell = null) : ObservableObject
{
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
            UpdatePhase.Failed => $"voxt {current} · {u!.Error}",
            _ => $"voxt {current}",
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
