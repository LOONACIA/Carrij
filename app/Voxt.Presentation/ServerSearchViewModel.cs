using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Voxt.Client;

namespace Voxt.Presentation;

/// <summary>서버 목록의 한 줄. 단추의 스크린리더 도움말은 카드(SettingCard)가 제목·설명으로 붙인다.</summary>
public sealed record ServerItem(string Name, string Description, string ButtonText, bool Confirming,
    IRelayCommand ConnectCommand);

public sealed partial class ServerSearchViewModel(ServerViewModel serverCard, AppSettings settings,
    DictationService dictation, IUiDispatcher dispatcher, Action refreshModelLock) : ObservableObject
{
    private static readonly TimeSpan SearchDuration = TimeSpan.FromSeconds(5);
    private readonly Dictionary<string, DiscoveredServer> _found = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _searchCts;
    private bool _searching;
    private bool _searched;
    private string? _searchError;

    public ObservableCollection<ServerItem> Items { get; } = [];
    [ObservableProperty] private string _emptyText = "";
    [ObservableProperty] private string _searchButtonText = "찾기";
    [ObservableProperty] private bool _canSearch = true;
    [ObservableProperty] private Hint _searchHint = Hint.Empty;
    [ObservableProperty] private string _manualAddress = "";

    private CancellationTokenSource? _localSearch;

    internal void StopLocalSearch()
    {
        _localSearch?.Cancel();
        _localSearch = null;
    }

    // 원격 목록과 찾기 단추의 상태는 건드리지 않는다.
    internal async Task FindLocalAsync(Action<Hint> show)
    {
        StopLocalSearch();
        using var cts = _localSearch = new CancellationTokenSource();
        try
        {
            await dictation.Discovery.BrowseAsync(SearchDuration, server =>
            {
                if (!server.IsLocal) return;
                dispatcher.Post(() =>
                {
                    if (_localSearch != cts) return;
                    show(LocalServerHint(server));
                    cts.Cancel();
                });
            }, cts.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Warn($"서버 찾기 오류: {ex.Message}");
        }
        finally
        {
            if (_localSearch == cts) _localSearch = null;
        }
    }

    internal Hint LocalServerHint(DiscoveredServer server) => new(
        $"{dictation.Conventions.ThisDeviceTopic} 이미 voxt 서버로 쓰이고 있습니다 (‘{server.Name}’). 같은 모델을 한 번 더 올리지 않으려면 서버 목록에서 이 서버에 연결하세요.");

    internal void Stop()
    {
        StopLocalSearch();
        _confirmDisconnect = false;
        _reconnectCts?.Cancel();
        _searchCts?.Cancel();
    }

    internal void RefreshServerList()
    {
        var s = settings.Server;
        bool remote = dictation.IsRemote;
        // 서버 상태는 모델을 받는 동안 0.5초마다 바뀐다. 목록을 매번 새로 만들면 누르려던 "연결" 단추와 키보드 포커스가 사라지므로
        // 목록에 보이는 것(고른 서버와 그 연결 상태)이 바뀔 때만 다시 그린다
        var listKey = $"{s.Url}|{s.Id}|{(remote ? serverCard.ConnectionText() : "")}|{dictation.IsRevoked}";
        if (serverCard.IsExpanded && listKey != _renderedListKey) RenderServerList();
    }

    private string? _renderedListKey;

    // ---------------- 찾기 ----------------

    internal void Close()
    {
        _reconnectCts?.Cancel();
        _searchCts?.Cancel();
        _searchCts = null;
        _searching = false;
        serverCard.Pairing.ClosePairing();
        RenderServerList();
    }

    /// <summary>
    /// "찾기": 같은 네트워크에서 voxt 서버를 한 번(5초) 찾는다. 찾는 대로 목록에 더한다.
    /// 처음에는 펼칠 때마다·펼쳐 둔 동안 계속 찾았는데, 원격에 연결해 둔 채로도 mDNS가 계속 돌고
    /// 목록이 저절로 바뀌어 누르려던 단추가 움직였다. 필요할 때 누르는 편이 낫다.
    /// </summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task SearchServersAsync()
    {
        if (_searching) return;
        _searchCts?.Cancel();
        var cts = _searchCts = new CancellationTokenSource();
        _found.Clear();
        _searching = true;
        _searchError = null;
        RenderServerList();
        try
        {
            await dictation.Discovery.BrowseAsync(SearchDuration, server => dispatcher.Post(() =>
            {
                if (cts.IsCancellationRequested) return;
                _found[server.Instance] = server;
                RenderServerList();
            }), cts.Token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Log.Warn($"서버 찾기 오류: {ex.Message}");
            _searchError = "서버를 찾지 못했습니다 (네트워크 오류). 아래에 주소를 직접 입력해 보세요.";
        }
        if (cts.IsCancellationRequested) return; // 접었거나 다시 찾기 시작함
        _searching = false;
        _searched = true;
        RenderServerList();
        // 누른 단추의 결과이므로 스크린리더에 알린다
        SearchHint = new Hint(_searchError is not null ? "찾기 오류" : _found.Count > 0 ? $"{_found.Count}대 찾음" : "찾지 못함",
            _searchError is not null ? HintTone.Error : HintTone.Normal);
    }

    private void UpdateSearchHint()
    {
        SearchButtonText = _searching ? "찾는 중…" : _searched ? "다시 찾기" : "찾기";
        CanSearch = !_searching;
        SearchHint = new Hint(_searching ? (_found.Count > 0 ? $"{_found.Count}대 · 찾는 중…" : "")
            : _found.Count > 0 ? $"{_found.Count}대" : "", HintTone.Normal, announce: false);
    }

    internal void RenderServerList()
    {
        _renderedListKey = $"{settings.Server.Url}|{settings.Server.Id}|{(dictation.IsRemote ? serverCard.ConnectionText() : "")}|{dictation.IsRevoked}";
        Items.Clear();
        UpdateSearchHint();
        // 지금 쓰는 서버가 찾은 목록에 없으면(주소로 연결했거나 아직 못 찾음) 맨 위에 따로 보인다: 연결 끊기가 늘 보이게
        if (dictation.IsRemote && !_found.Values.Any(IsCurrent) && ServerDiscovery.ParseAddress(settings.Server.Url!) is { } currentUri)
        {
            var s = settings.Server;
            var name = string.IsNullOrWhiteSpace(s.Name) ? "원격 서버" : s.Name;
            Items.Add(Item(true, currentUri, name, s.Id, $"{ServerViewModel.HostOf(s.Url!)} · {serverCard.ConnectionText()}"));
        }
        if (_found.Count == 0)
        {
            EmptyText = _searching ? "같은 네트워크에서 voxt 서버를 찾고 있습니다."
                : _searchError is not null ? _searchError
                : _searched ? $"찾은 서버가 없습니다. 서버가 켜져 있고 {dictation.Conventions.WithThisDevice} 같은 공유기에 연결돼 있는지 확인하세요."
                : "'찾기'를 누르면 같은 네트워크에서 voxt 서버를 찾습니다.";
            return;
        }
        EmptyText = "";
        foreach (var server in _found.Values.OrderBy(s => s.Name, StringComparer.CurrentCulture))
        {
            bool current = IsCurrent(server);
            var parts = new List<string>();
            if (server.Model is { } model) parts.Add(model);
            parts.Add(server.Address.ToString());
            if (current) parts.Add(serverCard.ConnectionText());
            Items.Add(Item(current, server.BaseUri, server.Name, server.Id, string.Join(" · ", parts), server.HostedByApp));
        }
    }

    private bool _confirmDisconnect;

    /// <summary>
    /// 서버 줄의 단추. 지금 쓰는 서버는 "연결 끊기"(한 번 더 눌러 확인), 서버가 이 PC의 연결을 해제했으면 "다시 페어링".
    /// 그 밖에는 "연결": 기억한 토큰으로 먼저 붙어 본다.
    /// </summary>
    private ServerItem Item(bool current, Uri baseUri, string name, string? serverId, string description, bool hostedByApp = false)
    {
        bool revoked = current && dictation.IsRevoked;
        bool confirming = current && !revoked && _confirmDisconnect;
        return new(name, description,
            !current ? "연결" : revoked ? "다시 페어링" : confirming ? "정말 끊기" : "연결 끊기",
            confirming,
            new RelayCommand(() =>
            {
                if (!current) ConnectTo(baseUri, name, serverId, hostedByApp);
                else if (revoked) serverCard.Pairing.BeginPairing(baseUri, name, hostedByApp: hostedByApp);
                else Disconnect();
            }));
    }

    /// <summary>"연결 끊기": 첫 번째 누름은 "정말 끊기"로 바꾸기만, 두 번째에 끊는다 (다시 쓰려면 페어링해야 하므로).</summary>
    private async void Disconnect()
    {
        if (dictation.ServerLockReason() is { } reason)
        {
            SearchHint = new Hint(reason, HintTone.Error);
            return;
        }
        if (!_confirmDisconnect)
        {
            _confirmDisconnect = true;
            RenderServerList();
            return;
        }
        _confirmDisconnect = false;
        var name = string.IsNullOrWhiteSpace(settings.Server.Name) ? "원격 서버" : settings.Server.Name;
        var outcome = await dictation.DisconnectAsync(CancellationToken.None);
        serverCard.WantRemote = true; // 서버 찾기를 펼친 채로 두어 다른 서버를 고르거나 다시 연결할 수 있게
        serverCard.ServerNotice = outcome switch
        {
            UnpairOutcome.Removed => $"{name}와 연결을 끊었습니다 · 서버를 골라 페어링하면 다시 연결됩니다",
            UnpairOutcome.Outdated => $"{dictation.Conventions.ThisDevice}에서 {name}의 연결을 지웠습니다 · 예전 서버라 서버 목록에는 남아 있습니다 (Mac에서 pair --remove)",
            _ => $"{name}에 닿지 못해 {dictation.Conventions.ThisDevice}에서만 연결을 지웠습니다 · 서버 목록에서 지우려면 Mac에서 pair --remove",
        };
        refreshModelLock();
        RenderServerList();
        SearchHint = new Hint("연결을 끊었습니다", HintTone.Normal);
    }

    private bool IsCurrent(DiscoveredServer server)
    {
        var s = settings.Server;
        if (string.IsNullOrWhiteSpace(s.Url)) return false;
        if (!string.IsNullOrEmpty(s.Id) && server.Id is not null)
            return string.Equals(s.Id, server.Id, StringComparison.OrdinalIgnoreCase);
        return string.Equals(ServerViewModel.HostOf(s.Url), ServerViewModel.HostOf(server.BaseUri.ToString()), StringComparison.OrdinalIgnoreCase);
    }

    // ---------------- 연결 ----------------

    private CancellationTokenSource? _reconnectCts;

    /// <summary>
    /// "원격 서버"를 골랐을 때: 전에 쓰던 원격 서버가 있으면 저장된 토큰으로 먼저 다시 붙어 본다 (원격 → 이 PC → 원격).
    /// 안 되면(꺼졌거나 주소가 바뀜, 연결이 해제됨) 같은 네트워크를 한 번 찾는다.
    /// </summary>
    internal async void BeginRemote()
    {
        if (settings.Server.Remembered is { } r && await TryReconnectAsync(null, r.Name ?? "이전 서버")) return;
        if (!_searching) await SearchServersAsync();
    }

    /// <summary>목록이나 주소 칸에서 "연결": 기억해 둔 그 서버면 토큰으로 먼저 붙고, 처음이거나 연결이 해제됐을 때만 페어링한다.</summary>
    private async void ConnectTo(Uri baseUri, string name, string? serverId, bool? hostedByApp = false)
    {
        if (Remembers(baseUri, serverId) && await TryReconnectAsync(baseUri, name)) return;
        serverCard.Pairing.BeginPairing(baseUri, name, hostedByApp: hostedByApp);
    }

    private bool Remembers(Uri baseUri, string? serverId)
    {
        if (settings.Server.Remembered is not { Token.Length: > 0 } r) return false;
        if (!string.IsNullOrEmpty(r.Id) && serverId is not null) return string.Equals(r.Id, serverId, StringComparison.OrdinalIgnoreCase);
        return r.Url is not null && string.Equals(ServerViewModel.HostOf(r.Url), ServerViewModel.HostOf(baseUri.ToString()), StringComparison.OrdinalIgnoreCase);
    }

    private async Task<bool> TryReconnectAsync(Uri? baseUri, string name)
    {
        if (dictation.ServerLockReason() is { } reason)
        {
            SearchHint = new Hint(reason, HintTone.Error);
            return false;
        }
        _reconnectCts?.Cancel();
        var cts = _reconnectCts = new CancellationTokenSource();
        SearchHint = new Hint($"{name}에 다시 연결하는 중…", HintTone.Normal);
        bool hadToken = settings.Server.Remembered is not null;
        bool ok;
        try
        {
            ok = await dictation.ReconnectRememberedAsync(baseUri, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return true; // 창을 닫았거나 접었다: 더 하지 않는다
        }
        if (cts.IsCancellationRequested) return true;
        if (ok)
        {
            SearchHint = new Hint("", HintTone.Normal, announce: false);
            serverCard.IsExpanded = false; // 연결했으니 접는다
            return true;
        }
        // 기억이 지워졌으면 서버가 이 PC의 연결을 끊은 것: 페어링으로 넘어간다
        SearchHint = new Hint(hadToken && settings.Server.Remembered is null
            ? $"서버에서 {dictation.Conventions.ThisDevice}의 연결이 해제돼 다시 페어링해야 합니다" : "", HintTone.Normal);
        return false;
    }

    [RelayCommand]
    private void ConnectManual()
    {
        var uri = ServerDiscovery.ParseAddress(ManualAddress);
        if (uri is null)
        {
            serverCard.RequestFocus(FocusTarget.ManualAddress);
            SearchHint = new Hint("주소 형식이 잘못됐습니다", HintTone.Error);
            return;
        }
        // 찾기에 보인 서버면 그 정보로 (Windows PC가 공유하는 서버는 Mac 명령 대신 코드 안내). 모르면 둘 다 안내한다
        var known = _found.Values.FirstOrDefault(s => string.Equals(s.BaseUri.Host, uri.Host, StringComparison.OrdinalIgnoreCase) && s.Port == uri.Port);
        if (known is not null) ConnectTo(known.BaseUri, known.Name, known.Id, known.HostedByApp);
        else ConnectTo(uri, uri.Host, null, hostedByApp: null);
    }
}
