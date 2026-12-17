using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Voxt.Client;

namespace Voxt.Presentation;

/// <summary>
/// 원격 서버가 이 앱보다 예전 버전이면 설정 창 맨 위에 알리고, 누르면 서버가 스스로 업데이트하게 한다 (설계 §6.7).
/// 앱에서 업데이트할 수 없는 서버(옛 서버, 손으로 띄운 서버)면 Mac 터미널에서 실행할 명령을 복사하게 한다. 저절로 업데이트하지 않는다.
/// </summary>
public sealed partial class ServerUpdateViewModel(DictationService dictation, IClipboard clipboard, IUiDispatcher dispatcher,
    TimeProvider time, string appVersion) : ObservableObject
{
    private enum Phase { Idle, Updating, NeedsCommand, Copied, Manual, Notified, Failed, Dismissed }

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
        if (_phase == Phase.Idle && mode == "manual") _phase = Phase.Manual;

        NoticeVisible = _phase == Phase.Updating || older && _phase != Phase.Dismissed;
        string versions = server is null ? "" : UiText.Current.Versions(ServerVersion.Display(server), ServerVersion.Display(appVersion));
        NoticeText = _phase switch
        {
            Phase.Updating => UiText.Current.UpdatingServer,
            Phase.NeedsCommand => UiText.Current.CommandRequired,
            Phase.Copied => UiText.Current.UpdateCopied,
            Phase.Manual => UiText.Current.UpdateManually(versions),
            Phase.Notified => UiText.Current.Notified,
            Phase.Failed => UiText.Current.RetryError(_error),
            _ => UiText.Current.ServerUpdate(versions),
        };
        ButtonText = _phase is Phase.NeedsCommand or Phase.Copied ? UiText.Current.CopyCommand : mode == "app" ? UiText.Current.NotifyServer : UiText.Current.UpdateServer;
        ButtonEnabled = _phase != Phase.Updating;
        ButtonVisible = _phase is not (Phase.Manual or Phase.Notified);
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
                ServerUpdateResult.NeedsCommand => Phase.NeedsCommand,
                ServerUpdateResult.Manual => Phase.Manual,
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
