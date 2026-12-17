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
        string versions = server is null ? "" : $" (서버 {ServerVersion.Display(server)} · 이 앱 {ServerVersion.Display(appVersion)})";
        NoticeText = _phase switch
        {
            Phase.Updating => "서버를 업데이트하는 중 · 끝나면 다시 연결합니다",
            Phase.NeedsCommand => "앱에서 업데이트할 수 없는 서버입니다 · 명령을 복사해 Mac 터미널에서 실행하세요",
            Phase.Copied => "명령을 복사했습니다 · Mac 터미널에 붙여 넣으면 서버를 업데이트합니다",
            Phase.Manual => $"서버에 새 버전이 있습니다{versions} · 서버 컴퓨터에서 업데이트하세요",
            Phase.Notified => "서버 PC에 알렸습니다 · 그 PC에서 voxt를 업데이트하면 서버도 함께 바뀝니다",
            Phase.Failed => $"{_error} · 다시 눌러 보세요",
            _ => $"서버에 새 버전이 있습니다{versions}",
        };
        ButtonText = _phase is Phase.NeedsCommand or Phase.Copied ? "명령 복사" : mode == "app" ? "서버 PC에 알리기" : "서버 업데이트";
        ButtonEnabled = _phase != Phase.Updating;
        ButtonVisible = _phase is not (Phase.Manual or Phase.Notified);
    }

    [RelayCommand]
    private async Task Apply()
    {
        if (_phase is Phase.NeedsCommand or Phase.Copied)
        {
            _phase = clipboard.TrySetText(ServerInvite.UpdateCommand) ? Phase.Copied : Fail("클립보드에 복사하지 못했습니다");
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
            if (result == ServerUpdateResult.Current) dictation.ShowInfo("서버가 최신입니다", "더 새 서버 릴리스가 없습니다");
            if (result == ServerUpdateResult.Updating) _ = GiveUpLaterAsync(attempt);
        }
        catch (Exception ex)
        {
            if (attempt != _attempt) return;
            _phase = Fail(ex is ServerRejectedException ? ex.Message : $"업데이트를 부탁하지 못했습니다: {TranscriptionClient.DescribeError(ex)}");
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
            _phase = Fail("서버가 새 버전으로 다시 연결되지 않았습니다. 서버 컴퓨터에서 서버가 켜져 있는지 확인하세요");
            Refresh();
        });
    }
}
