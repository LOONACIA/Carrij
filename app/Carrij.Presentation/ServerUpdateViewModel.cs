using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Carrij.Client;

namespace Carrij.Presentation;

/// <summary>
/// 원격 서버가 이 앱보다 예전 버전이면 설정 창 맨 위에 알리고, 누르면 서버가 스스로 업데이트하게 한다 (설계 §6.7).
/// 손으로 띄운 서버면 Mac 터미널에서 실행할 명령을 복사하게 한다. 저절로 업데이트하지 않는다.
/// 앱 업데이트 카드와 같은 흐름: 갈 버전과 지금 버전, 릴리스 노트 요약, 전체 보기 링크.
/// </summary>
public sealed partial class ServerUpdateViewModel(DictationService dictation, IClipboard clipboard, IUiDispatcher dispatcher,
    TimeProvider time, string appVersion, Updater? updater = null, IShell? shell = null,
    Func<string, Task<IReadOnlyList<string>>>? fetchNotes = null) : ObservableObject
{
    private string? _notesVersion;
    private IReadOnlyList<string> _fetchedNotes = [];

    private enum Phase { Idle, Updating, NeedsCommand, Copied, Notified, Failed, Dismissed }

    /// <summary>다시 시작한 서버가 새 버전으로 붙기를 이만큼 기다린다.</summary>
    private static readonly TimeSpan ReconnectWait = TimeSpan.FromMinutes(3);

    private Phase _phase;
    private string? _error;
    private int _attempt;

    [ObservableProperty] private bool _noticeVisible;
    [ObservableProperty] private string _noticeText = "";
    [ObservableProperty] private string _buttonText = "";
    [ObservableProperty] private bool _buttonEnabled;
    [ObservableProperty] private bool _buttonVisible = true;
    [ObservableProperty] private IReadOnlyList<string> _notes = [];
    [ObservableProperty] private bool _notesVisible;
    [ObservableProperty] private bool _notesLinkVisible;

    /// <summary>서버가 업데이트하면 갈 버전 (이 앱과 최신 릴리스 중 새것).</summary>
    private string Target => ServerVersion.Display(Updater.ServerTarget(appVersion, updater?.NewVersion));

    [RelayCommand]
    private void OpenNotes() => shell?.Open(ReleaseNotes.PageUrl(Target));

    public void Refresh()
    {
        var server = dictation.RemoteServerVersion;
        bool older = ServerVersion.IsOlder(server, appVersion);
        // 원격 서버를 그만 썼거나, 서버가 새 버전이 됐으면 끝. 업데이트하는 중에는 서버가 다시 붙어 버전을 알릴 때까지 기다린다
        if (!dictation.IsRemote) _phase = Phase.Idle;
        else if (_phase == Phase.Updating) { if (server is not null && !older) _phase = Phase.Idle; }
        else if (!older) _phase = Phase.Idle;
        // 서버가 알려 준 방법 (설계 §6.7): 손으로 띄운 서버는 서버 컴퓨터에서, 앱이 공유하는 서버는 그 PC에 알리기만
        var mode = dictation.RemoteServerUpdateMode;
        if (_phase == Phase.Idle && mode == "manual") _phase = Phase.NeedsCommand;

        NoticeVisible = _phase == Phase.Updating || older && _phase != Phase.Dismissed;
        string target = Target;
        NoticeText = _phase switch
        {
            Phase.Updating => UiText.Current.UpdatingServer,
            Phase.NeedsCommand => UiText.Current.CommandRequired,
            Phase.Copied => UiText.Current.UpdateCopied,
            Phase.Notified => UiText.Current.Notified,
            Phase.Failed => UiText.Current.RetryError(_error),
            _ => UiText.Current.ServerUpdateAvailable(target, server is null ? "?" : ServerVersion.Display(server)),
        };
        ButtonText = _phase is Phase.NeedsCommand or Phase.Copied ? UiText.Current.CopyCommand : mode == "app" ? UiText.Current.NotifyServer : UiText.Current.UpdateServer;
        ButtonEnabled = _phase != Phase.Updating;
        ButtonVisible = _phase != Phase.Notified;

        bool showNotes = NoticeVisible && _phase != Phase.Updating;
        if (showNotes && _notesVersion != target) LoadNotes(target);
        Notes = showNotes && _notesVersion == target ? _fetchedNotes : [];
        NotesVisible = Notes.Count > 0;
        NotesLinkVisible = showNotes && shell is not null;
    }

    private async void LoadNotes(string version)
    {
        _notesVersion = version;
        _fetchedNotes = [];
        var notes = await (fetchNotes ?? ReleaseNotes.FetchAsync)(version);
        dispatcher.Post(() =>
        {
            if (_notesVersion != version) return;
            _fetchedNotes = notes;
            Refresh();
        });
    }

    [RelayCommand]
    private async Task Apply()
    {
        if (_phase is Phase.NeedsCommand or Phase.Copied)
        {
            _phase = clipboard.TrySetText(ServerInvite.UpdateCommand) ? Phase.Copied : Fail(UiText.Current.CopyFailed);
            Refresh();
            return;
        }
        // 이 PC가 녹음·받아쓰는 중이면 서버를 다시 시작시키지 않는다 (앱 업데이트와 같다). 서버 PC에 알리기는 다시 시작하지 않아 괜찮다
        if (dictation.RemoteServerUpdateMode != "app" && dictation.ServerLockReason() is { } reason)
        {
            dictation.ShowInfo(UiText.Current.UpdateBlocked, reason);
            return;
        }
        _phase = Phase.Updating;
        int attempt = ++_attempt;
        Refresh();
        try
        {
            var result = await dictation.UpdateRemoteServerAsync(CancellationToken.None);
            if (attempt != _attempt) return;
            _phase = result switch
            {
                ServerUpdateResult.Updating => Phase.Updating,
                ServerUpdateResult.Manual => Phase.NeedsCommand,
                ServerUpdateResult.Notified => Phase.Notified,
                // 최신 릴리스가 서버보다 새것이 아니다 (앱이 시험판이거나 릴리스 전): 더 할 것이 없어 알림을 닫는다
                _ => Phase.Dismissed,
            };
            if (result == ServerUpdateResult.Current) dictation.ShowInfo(UiText.Current.ServerCurrent, UiText.Current.NoNewServer);
            if (result == ServerUpdateResult.Updating) _ = GiveUpLaterAsync(attempt);
        }
        catch (Exception ex)
        {
            if (attempt != _attempt) return;
            _phase = Fail(ex is ServerRejectedException ? ex.Message : UiText.Current.RequestFailed(TranscriptionClient.DescribeError(ex)));
        }
        Refresh();
    }

    private Phase Fail(string error)
    {
        _error = error;
        return Phase.Failed;
    }

    /// <summary>서버가 새 버전으로 다시 붙지 않으면 "업데이트하는 중"에 머물지 않고 알린다.</summary>
    private async Task GiveUpLaterAsync(int attempt)
    {
        await Task.Delay(ReconnectWait, time);
        dispatcher.Post(() =>
        {
            if (attempt != _attempt || _phase != Phase.Updating) return;
            _phase = Fail(UiText.Current.NoReconnect);
            Refresh();
        });
    }
}
