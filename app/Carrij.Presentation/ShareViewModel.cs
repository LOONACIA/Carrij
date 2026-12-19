using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Carrij.Client;

namespace Carrij.Presentation;

public sealed record SharedDeviceItem(string Name, string Description, bool Confirming, IRelayCommand RemoveCommand)
{
    public string ButtonText => Confirming ? UiText.Current.ConfirmDisconnect : UiText.Current.RemoveDevice;
    public string AutomationName => UiText.Current.DisconnectName(Name);
}

/// <summary>
/// "같은 네트워크에 공유" (설계 §6.7 "Windows PC가 서버를 공유"): 이 PC의 서버를 다른 PC에도 나눠 주고,
/// 다른 PC를 연결할 6자리 코드와 연결한 PC 목록을 보인다. 코드를 보이는 동안 3초마다 목록을 다시 읽어 새로 연결된 PC를 알린다.
/// </summary>
public sealed partial class ShareViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(3);

    private readonly SettingsService _settings;
    private readonly DictationService _dictation;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly Func<bool> _wantRemote;
    private ITimer? _poll;
    private PairingCode? _code;
    private HashSet<string>? _knownDevices;
    private string? _confirmRemove;
    private bool _changing;

    public ShareViewModel(SettingsService settings, DictationService dictation, IUiDispatcher dispatcher, TimeProvider time, Func<bool> wantRemote)
    {
        _settings = settings;
        _dictation = dictation;
        _dispatcher = dispatcher;
        _time = time;
        _wantRemote = wantRemote;
    }

    private ServerSettings Server => _settings.Current.Server;
    public static string ComputerName => Environment.MachineName;

    [ObservableProperty] private bool _visible;
    [ObservableProperty] private bool _rowEnabled;
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private Hint _networkNotice = Hint.Empty;
    [ObservableProperty] private bool _isExpanded;
    [ObservableProperty] private bool _canExpand;
    [ObservableProperty] private string _codeText = "";
    [ObservableProperty] private string _codeName = "";
    [ObservableProperty] private bool _codeVisible;
    [ObservableProperty] private string _codeDescription = "";
    [ObservableProperty] private Hint _hint = Hint.Empty;
    [ObservableProperty] private string _devicesDescription = "";
    public ObservableCollection<SharedDeviceItem> Devices { get; } = [];

    private bool _isOn;
    /// <summary>켜고 끄기. 바꾸는 동안(관리자 확인) 체크는 실제 설정을 따라 되돌아갈 수 있다.</summary>
    public bool IsOn
    {
        get => _isOn;
        set
        {
            if (!SetProperty(ref _isOn, value) || _changing || value == Server.Share) return;
            _ = ChangeAsync(value);
        }
    }

    private async Task ChangeAsync(bool on)
    {
        _changing = true;
        RowEnabled = false;
        Hint = on ? new Hint(UiText.Current.ApproveFirewall, HintTone.Normal) : Hint.Empty;
        bool ok;
        try
        {
            ok = await _dictation.SetShareAsync(on);
        }
        catch (Exception ex)
        {
            Log.Warn($"공유를 바꾸지 못함: {ex.Message}");
            ok = false;
        }
        _changing = false;
        Hint = ok ? Hint.Empty
            : on ? new Hint(UiText.Current.FirewallCanceled, HintTone.Warning)
            : Hint.Empty;
        if (!ok || !on) StopCode();
        Refresh();
        if (ok && on)
        {
            IsExpanded = true;
            await LoadDevicesAsync();
        }
    }

    public void Refresh()
    {
        bool remote = _dictation.IsRemote || _wantRemote();
        Visible = _dictation.CanShare;
        // 원격 서버를 쓰거나 고르지 않았으면 나눠 줄 이 PC의 서버가 없다 (흐리게 하고 이유를 적는다)
        bool local = !remote && Server.RunLocal;
        RowEnabled = local && !_changing;
        if (!_changing) SetProperty(ref _isOn, Server.Share, nameof(IsOn));
        bool sharing = local && Server.Share;
        CanExpand = sharing;
        if (!sharing) IsExpanded = false;
        // 방화벽 규칙은 개인 네트워크에만 연다 (설계 §6.7): 공용 네트워크에서는 켜도 다른 PC가 닿지 못한다
        var publicNetworks = local ? PublicNetworks() : [];
        if (!_shownNetworks.SequenceEqual(publicNetworks))
        {
            _shownNetworks = publicNetworks;
            NetworkNotice = publicNetworks.Count == 0 ? Hint.Empty
                : new Hint(UiText.Current.PublicNetwork(string.Join("', '", publicNetworks)), HintTone.Warning);
        }
        Description = !local
            ? UiText.Current.ShareLocalOnly
            : !Server.Share
                ? UiText.Current.ShareHelp
                : UiText.Current.ShareInstructions(ComputerName, Devices.Count);
    }

    private IReadOnlyList<string> _shownNetworks = [];
    private IReadOnlyList<string> _publicNetworks = [];
    private DateTimeOffset _publicCheckedAt = DateTimeOffset.MinValue;

    /// <summary>Refresh가 자주 불리므로(서버 상태가 바뀔 때마다) 몇 초에 한 번만 운영체제에 묻는다.</summary>
    internal void ForgetNetworks() => _publicCheckedAt = DateTimeOffset.MinValue;

    private IReadOnlyList<string> PublicNetworks()
    {
        var now = _time.GetUtcNow();
        if (now - _publicCheckedAt < TimeSpan.FromSeconds(5)) return _publicNetworks;
        _publicCheckedAt = now;
        return _publicNetworks = _dictation.PublicNetworks();
    }

    partial void OnIsExpandedChanged(bool value)
    {
        if (value) _ = LoadDevicesAsync();
        else StopCode();
    }

    /// <summary>"PC 연결": 코드를 열고 5분 동안 보인다.</summary>
    [RelayCommand]
    private async Task ShowCodeAsync()
    {
        try
        {
            _code = await ServerHost.OpenPairingAsync(Server);
        }
        catch (Exception ex)
        {
            Log.Warn($"연결 코드를 열지 못함: {ex.Message}");
            Hint = new Hint(UiText.Current.CodeFailed(ex.Message), HintTone.Error);
            return;
        }
        Hint = Hint.Empty;
        _knownDevices = [.. Devices.Select(d => d.Name)];
        var c = _code.Code;
        CodeText = $"{c[..3]} {c[3..]}";
        CodeName = UiText.Current.CodeName(string.Join(' ', c.ToCharArray()));
        CodeVisible = true;
        RenderCodeDescription();
        _poll?.Dispose();
        _poll = _time.CreateTimer(_ => _dispatcher.Post(() => _ = PollAsync()), null, PollInterval, PollInterval);
    }

    private void RenderCodeDescription()
    {
        if (_code is null) return;
        var left = _code.Expires - _time.GetUtcNow();
        CodeDescription = UiText.Current.CodeHelp(ComputerName, Math.Max(0, (int)Math.Ceiling(left.TotalMinutes)));
    }

    private async Task PollAsync()
    {
        if (_code is null) return;
        if (_time.GetUtcNow() >= _code.Expires)
        {
            StopCode();
            Hint = new Hint(UiText.Current.CodeExpired, HintTone.Normal);
            return;
        }
        RenderCodeDescription();
        await LoadDevicesAsync();
        var added = Devices.Select(d => d.Name).Where(n => _knownDevices?.Contains(n) == false).ToList();
        if (added.Count > 0)
        {
            StopCode(); // 코드는 한 번만 쓰인다
            Hint = new Hint(UiText.Current.Added(string.Join(", ", added)), HintTone.Normal);
        }
    }

    private void StopCode()
    {
        _poll?.Dispose();
        _poll = null;
        _code = null;
        CodeVisible = false;
    }

    private async Task LoadDevicesAsync()
    {
        IReadOnlyList<PairedDevice> devices;
        try
        {
            devices = await ServerHost.ListPairedAsync(Server);
        }
        catch (Exception ex)
        {
            Log.Warn($"연결한 PC 목록을 읽지 못함: {ex.Message}");
            DevicesDescription = UiText.Current.DeviceListFailed;
            return;
        }
        Devices.Clear();
        foreach (var d in devices.OrderBy(d => d.Name, StringComparer.CurrentCulture))
        {
            bool confirming = _confirmRemove == d.Id;
            Devices.Add(new SharedDeviceItem(d.Name,
                d.LastSeen is { } seen ? UiText.Current.LastSeen(seen.ToLocalTime()) : UiText.Current.NeverUsed,
                confirming, new AsyncRelayCommand(() => RemoveAsync(d))));
        }
        DevicesDescription = devices.Count == 0 ? UiText.Current.NoDevices : UiText.Current.DeviceCount(devices.Count);
        Refresh();
    }

    private async Task RemoveAsync(PairedDevice device)
    {
        if (_confirmRemove != device.Id)
        {
            _confirmRemove = device.Id; // 한 번 더 눌러야 끊는다
            await LoadDevicesAsync();
            return;
        }
        _confirmRemove = null;
        try
        {
            await ServerHost.RemovePairedAsync(Server, device.Id);
            Log.Info($"공유하는 서버에서 PC 연결을 끊음: {device.Name}");
            Hint = new Hint(UiText.Current.DeviceRemoved(device.Name), HintTone.Normal);
        }
        catch (Exception ex)
        {
            Hint = new Hint(UiText.Current.DisconnectFailed(ex.Message), HintTone.Error);
        }
        await LoadDevicesAsync();
    }

    public void Dispose() => StopCode();
}
