using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Voxt.Client;

namespace Voxt.Presentation;

public interface IClipboard
{
    bool TrySetText(string text);
}

public sealed partial class InviteViewModel : ObservableObject, IDisposable
{
    private readonly ServerViewModel _server;
    private readonly DictationService _dictation;
    private readonly IUiDispatcher _dispatcher;
    private readonly IClipboard _clipboard;
    private readonly TimeProvider _time;
    private readonly Action _refreshModelLock;
    private ITimer? _timer;
    private bool _copied;
    private bool _disposed;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(InviteRowVisible))]
    private bool _invitePanelVisible;
    public bool InviteRowVisible => !InvitePanelVisible;
    [ObservableProperty] private string _installCommandText = "";
    [ObservableProperty] private string _pairCommandText = "";
    [ObservableProperty] private string _pairPanelCommandText = "";
    [ObservableProperty] private string _inviteModel = "2.0";
    [ObservableProperty] private Hint _inviteHint = Hint.Empty;

    internal InviteViewModel(ServerViewModel server, DictationService dictation, IUiDispatcher dispatcher,
        IClipboard clipboard, TimeProvider time, Action refreshModelLock)
    {
        _server = server;
        _dictation = dictation;
        _dispatcher = dispatcher;
        _clipboard = clipboard;
        _time = time;
        _refreshModelLock = refreshModelLock;
        dictation.InviteChanged += OnInviteChanged;
        RenderInvite();
    }

    // 컨트롤러는 UI 스레드에서 알린다: 그 자리에서 바로 그려야 뒤이어 띄운 안내(복사 실패 등)를 덮지 않는다
    private void OnInviteChanged()
    {
        if (_dispatcher.CheckAccess()) ApplyInviteChange();
        else _dispatcher.Post(ApplyInviteChange);
    }

    private void ApplyInviteChange()
    {
        if (_disposed) return;
        RenderInvite();
        if (_dictation.Invite is null && _dictation.LastInviteServer is not null)
        {
            if (_server.Pairing.PairPanelVisible) _server.Pairing.ClosePairing();
            _server.ServerNotice = null;
            _server.IsExpanded = false;
            _refreshModelLock();
        }
    }

    partial void OnInviteModelChanged(string value) => RenderInvite();

    private void RenderInvite() => Show(_dictation.Invite, InvitePanelVisible);

    internal void Show(ServerInvite? invite, bool open)
    {
        InvitePanelVisible = open && invite is not null;
        PairPanelCommandText = invite?.PairCommand ?? "";
        if (invite is null)
        {
            _timer?.Dispose();
            _timer = null;
            return;
        }
        InstallCommandText = invite.InstallCommand(InviteModel);
        PairCommandText = invite.PairCommand;
        var left = Math.Max(1, (int)Math.Ceiling((invite.Expires - _time.GetUtcNow().UtcDateTime).TotalMinutes));
        if (_timer is null && !_disposed)
        {
            var interval = TimeSpan.FromSeconds(10);
            _timer = _time.CreateTimer(_ => _dispatcher.Post(() =>
            {
                if (_timer is not null) RenderInvite();
            }), null, interval, interval);
        }
        if (!_copied && InvitePanelVisible)
            InviteHint = new Hint($"{_dictation.Conventions.ThisDeviceSubject} 서버를 기다리는 중… {left}분 남음", announce: false);
    }

    [RelayCommand]
    private void Open()
    {
        var invite = _dictation.StartInvite();
        InvitePanelVisible = true;
        RenderInvite();
        Copy(invite.InstallCommand(InviteModel)); // 그린 뒤에: 복사 결과(실패 안내 포함)가 기다리는 중 안내에 덮이지 않게
        _server.RequestFocus(FocusTarget.Invite);
    }

    [RelayCommand]
    private void Cancel()
    {
        InvitePanelVisible = false;
        if (!_server.Pairing.PairPanelVisible) _dictation.CancelInvite();
        RenderInvite();
    }

    [RelayCommand]
    private void CopyInstall()
    {
        if (_dictation.Invite is { } invite) Copy(invite.InstallCommand(InviteModel));
    }

    [RelayCommand]
    private void CopyPair()
    {
        if (_dictation.Invite is { } invite) Copy(invite.PairCommand);
    }

    [RelayCommand]
    private void CopyPairPanel()
    {
        if (_dictation.Invite is { } invite) Copy(invite.PairCommand, pairPanel: true);
    }

    private void Copy(string command, bool pairPanel = false)
    {
        bool ok = _clipboard.TrySetText(command);
        var text = ok ? "복사했습니다" : "클립보드를 쓸 수 없습니다. 위의 명령을 직접 골라 복사하세요";
        if (pairPanel) _server.Pairing.ShowPairHint(text, error: !ok);
        else InviteHint = new Hint(text, ok ? HintTone.Normal : HintTone.Error);
        if (!ok) return;
        _copied = true;
        _dispatcher.Post(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(2), _time);
            if (_disposed) return;
            _copied = false;
            RenderInvite();
        });
    }

    public void Dispose()
    {
        _disposed = true;
        _dictation.InviteChanged -= OnInviteChanged;
        _timer?.Dispose();
        _timer = null;
    }
}
