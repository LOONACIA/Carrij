using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Voxt.Server;

namespace Voxt.UI;

/// <summary>
/// 설정 창의 "음성 인식 서버" (설계 §6.7): 같은 네트워크의 원격 서버를 mDNS로 찾아 보여 주고,
/// 고르면 서버 컴퓨터의 pair 명령이 보여 주는 6자리 코드로 페어링해 이 기기 전용 토큰을 받는다.
/// </summary>
internal partial class SettingsWindow
{
    private const int CodeLength = 6;
    private static readonly TimeSpan SearchDuration = TimeSpan.FromSeconds(5);

    private readonly Dictionary<string, DiscoveredServer> _found = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _searchCts;
    private CancellationTokenSource? _pairCts;
    private (Uri BaseUri, string Name)? _pairTarget;
    private bool _searching;
    private bool _searched;
    private string? _searchError;
    private bool _pairing;
    private bool _normalizingCode;
    private bool _settingKind;
    /// <summary>"원격 서버"를 골랐지만 아직 페어링 전 (설정은 그대로 이 PC).</summary>
    private bool _wantRemote;
    /// <summary>이 PC로 돌아가지 못한 이유처럼 카드 설명에 잠시 띄울 말. 다음에 고르면 지운다.</summary>
    private string? _serverNotice;
    /// <summary>"이 PC"를 골랐지만 모델이 없어 받을지 묻는 중 (설정은 그대로).</summary>
    private bool _wantLocal;
    /// <summary>이 PC에 모델이 있는지 (<see cref="ServerHost.QueryLocalModelAsync"/>). 모델·장치가 바뀌면 다시 묻는다.</summary>
    private LocalModelStatus? _localModel;
    private string? _localModelKey;
    private bool _queryingModel;

    /// <summary>원격 서버도 이 PC도 고르지 않음 (처음 실행에 받기를 미뤘거나 "그만 받기").</summary>
    private bool ServerOff => !_controller.IsRemote && !Settings.Server.RunLocal;

    private void InitServerPicker()
    {
        ServerKindCombo.SelectionChanged += (_, _) => OnServerKindChanged();
        // 접으면 하던 찾기와 페어링을 멈춘다 (받을지 묻던 것도 취소)
        ServerCard.ExpandedChanged += expanded =>
        {
            if (expanded) OpenServerPicker();
            else
            {
                CloseServerPicker();
                if (_wantLocal) CancelLocal();
            }
        };
        LocalConfirmButton.Click += (_, _) => StartLocal();
        LocalCancelButton.Click += (_, _) => CancelLocal();
        StopDownloadButton.Click += (_, _) => StopLocal();
        RetryServerButton.Click += (_, _) => _controller.RestartServer();
        ServerStatusLine.Click += (_, _) =>
        {
            if (ServerCard.IsExpandable) ServerCard.IsExpanded = true;
            ServerCard.BringIntoView();
            ServerKindCombo.Focus();
        };
        ManualButton.Click += (_, _) => ConnectManual();
        SearchButton.Click += (_, _) => SearchServers();
        ManualAddress.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            ConnectManual();
        };
        CodeInput.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsAsciiDigit);
        CodeInput.TextChanged += (_, _) => OnCodeChanged();
        CodeInput.GotKeyboardFocus += (_, _) => RenderCode();
        CodeInput.LostKeyboardFocus += (_, _) => RenderCode();
        PairCancelButton.Click += (_, _) => ClosePairing();
        RenderCode();
    }

    /// <summary>
    /// 지금 연결 상태를 카드에 보여 준다. 설정·서버 상태가 바뀔 때마다 불린다.
    /// 유형 칸은 실제 설정을 따르되, "원격 서버"를 골라 페어링을 기다리는 동안은 그대로 두고 아직 이 PC에서 실행 중이라고 알린다.
    /// </summary>
    private void RefreshServerCard()
    {
        var s = Settings.Server;
        bool remote = _controller.IsRemote;
        bool off = ServerOff;
        if (remote) _wantRemote = false; // 페어링이 끝나 실제로 원격이 됨
        if (!off) _wantLocal = false;    // 받기로 해서 이 PC에서 돌거나, 원격이 됨
        bool showRemote = remote || _wantRemote;
        if (_wantLocal) SelectServerKind(remote: false);
        else if (off && !_wantRemote) SelectNoServerKind();
        else SelectServerKind(showRemote);
        ServerCard.Description = _serverNotice
            ?? (remote ? $"{(string.IsNullOrWhiteSpace(s.Name) ? "원격 서버" : s.Name)} · {HostOf(s.Url!)} · {ConnectionText()}"
                : _wantRemote ? (off ? "서버를 골라 페어링하면 연결됩니다" : "페어링하면 바뀝니다 · 지금은 이 PC에서 실행")
                : _wantLocal ? "모델을 받으면 이 PC에서 실행합니다"
                : off ? "아직 고르지 않았습니다 · 이 PC 또는 원격 서버"
                : "이 PC에서 모델을 실행합니다");
        // 이 PC면 펼칠 것이 없다 (▾를 숨기고 접는다 → 찾기도 멈춘다). 받을지 묻는 동안만 그 줄을 펼친다
        ServerCard.IsExpandable = showRemote || _wantLocal;
        ServerPicker.Visibility = showRemote ? Visibility.Visible : Visibility.Collapsed;
        LocalConfirm.Visibility = _wantLocal ? Visibility.Visible : Visibility.Collapsed;
        // 원격 서버를 쓰거나 고르지 않은 동안에는 다시 띄울 이 PC의 서버가 없다
        RestartServerButton.IsEnabled = !remote && !off;

        // 맨 위 카드: 받는 중이면 "그만 받기"
        DownloadNotice.Visibility = !remote && _controller.IsDownloadingModel ? Visibility.Visible : Visibility.Collapsed;
        if (_choiceDialog is not null || _wantLocal) RenderLocalModel();

        // 서버 상태는 모델을 받는 동안 0.5초마다 바뀐다. 목록을 매번 새로 만들면 누르려던 "연결" 단추와 키보드 포커스가 사라지므로
        // 목록에 보이는 것(고른 서버와 그 연결 상태)이 바뀔 때만 다시 그린다
        var listKey = $"{s.Url}|{s.Id}|{(remote ? ConnectionText() : "")}";
        if (ServerCard.IsExpanded && listKey != _renderedListKey) RenderServerList();
    }

    private string? _renderedListKey;

    /// <summary>원격 서버도 이 PC도 고르지 않았을 때: 유형 칸을 비운다.</summary>
    private void SelectNoServerKind()
    {
        _settingKind = true;
        try
        {
            ServerKindCombo.SelectedIndex = -1;
        }
        finally
        {
            _settingKind = false;
        }
    }

    private void SelectServerKind(bool remote)
    {
        _settingKind = true;
        try
        {
            ServerKindCombo.SelectedIndex = remote ? 1 : 0;
        }
        finally
        {
            _settingKind = false;
        }
    }

    /// <summary>
    /// 유형을 골랐을 때. "이 PC"는 바로 바꾸고, "원격 서버"는 아래에 서버 찾기를 펼친다 (페어링해야 실제로 바뀐다).
    /// </summary>
    private void OnServerKindChanged()
    {
        if (_settingKind) return;
        _serverNotice = null;
        if ((ServerKindCombo.SelectedItem as ComboBoxItem)?.Tag is "remote")
        {
            _wantRemote = true;
            _wantLocal = false;
            ServerCard.IsExpandable = true;
            ServerCard.IsExpanded = true; // 고르자마자 서버 찾기를 펼치고 한 번 찾는다
            if (!_searching && !_controller.IsRemote) SearchServers();
        }
        else
        {
            _wantRemote = false;
            if (_controller.IsRemote || ServerOff) BeginLocal();
        }
        RefreshModelLock(); // 모델 카드(페어링 전에는 고르지 못함)와 서버 카드를 함께
    }

    private static string HostOf(string url)
    {
        try
        {
            var uri = new Uri(url.Contains("://", StringComparison.Ordinal) ? url : "http://" + url);
            return uri.IsDefaultPort || uri.Port == ServerDiscovery.DefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}";
        }
        catch (UriFormatException)
        {
            return url;
        }
    }

    // ---------------- 찾기 ----------------

    /// <summary>서버 찾기를 펼쳤을 때: 지난번에 찾은 목록을 보여 준다. 찾기는 "찾기" 단추로만 한다.</summary>
    private void OpenServerPicker() => RenderServerList();

    private void CloseServerPicker()
    {
        _searchCts?.Cancel();
        _searchCts = null;
        _searching = false;
        ClosePairing();
        RenderServerList();
    }

    /// <summary>
    /// "찾기": 같은 네트워크에서 voxt 서버를 한 번(5초) 찾는다. 찾는 대로 목록에 더한다.
    /// 처음에는 펼칠 때마다·펼쳐 둔 동안 계속 찾았는데, 원격에 연결해 둔 채로도 mDNS가 계속 돌고
    /// 목록이 저절로 바뀌어 누르려던 단추가 움직였다. 필요할 때 누르는 편이 낫다.
    /// </summary>
    private async void SearchServers()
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
            await ServerDiscovery.BrowseAsync(SearchDuration, server => Dispatcher.BeginInvoke(() =>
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
        SetHint(ServerSearchHint, _searchError is not null ? "찾기 오류" : _found.Count > 0 ? $"{_found.Count}대 찾음" : "찾지 못함",
            _searchError is not null ? HintTone.Error : HintTone.Normal);
    }

    private void UpdateSearchHint()
    {
        SearchButton.Content = _searching ? "찾는 중…" : _searched ? "다시 찾기" : "찾기";
        SearchButton.IsEnabled = !_searching;
        SetHint(ServerSearchHint, _searching ? (_found.Count > 0 ? $"{_found.Count}대 · 찾는 중…" : "")
            : _found.Count > 0 ? $"{_found.Count}대" : "", HintTone.Normal, announce: false);
    }

    private void RenderServerList()
    {
        _renderedListKey = $"{Settings.Server.Url}|{Settings.Server.Id}|{(_controller.IsRemote ? ConnectionText() : "")}";
        ServerList.Children.Clear();
        UpdateSearchHint();
        if (_found.Count == 0)
        {
            ServerList.Children.Add(new TextBlock
            {
                Style = (Style)FindResource("Caption"),
                Margin = new Thickness(52, 4, 18, 12),
                Text = _searching ? "같은 네트워크에서 voxt 서버를 찾고 있습니다."
                    : _searchError is not null ? _searchError
                    : _searched ? "찾은 서버가 없습니다. 서버가 켜져 있고 이 PC와 같은 공유기에 연결돼 있는지 확인하세요."
                    : "'찾기'를 누르면 같은 네트워크에서 voxt 서버를 찾습니다.",
            });
            return;
        }
        foreach (var server in _found.Values.OrderBy(s => s.Name, StringComparer.CurrentCulture))
        {
            bool current = IsCurrent(server);
            var button = new Button
            {
                Style = Res("InkButton"),
                Content = current ? "다시 페어링" : "연결",
                MinWidth = 70,
            };
            button.Click += (_, _) => BeginPairing(server.BaseUri, server.Name);
            var parts = new List<string>();
            if (server.Model is { } model) parts.Add(model);
            parts.Add(server.Address.ToString());
            if (current) parts.Add(ConnectionText());
            ServerList.Children.Add(new SettingCard
            {
                Style = Res("InnerRow"),
                Header = server.Name,
                Description = string.Join(" · ", parts),
                Content = button,
            });
        }
    }

    /// <summary>
    /// 고른 원격 서버와 실제로 연결됐는지. 저장된 서버와 같다는 것만으로 "연결됨"이라 하지 않는다
    /// (토큰이 풀렸거나 서버가 꺼졌어도 목록에는 보이므로).
    /// </summary>
    private string ConnectionText() => _controller.ServerSummary().State switch
    {
        ServerState.Ready => "연결됨",
        ServerState.Error => "연결 안 됨",
        _ => "연결하는 중",
    };

    private bool IsCurrent(DiscoveredServer server)
    {
        var s = Settings.Server;
        if (string.IsNullOrWhiteSpace(s.Url)) return false;
        if (!string.IsNullOrEmpty(s.Id) && server.Id is not null)
            return string.Equals(s.Id, server.Id, StringComparison.OrdinalIgnoreCase);
        return string.Equals(HostOf(s.Url), HostOf(server.BaseUri.ToString()), StringComparison.OrdinalIgnoreCase);
    }

    // ---------------- 연결 ----------------

    // ---------------- 이 PC에서 (모델 받기) ----------------

    /// <summary>
    /// 유형 칸에서 "이 PC"를 골랐을 때. 모델이 다 있으면 바로 바꾸고, 없으면 크기를 보이고 받을지 묻는다
    /// (원격 서버를 쓰던 사람이 모르는 사이에 수 GB를 받지 않게).
    /// </summary>
    private async void BeginLocal()
    {
        _wantLocal = true;
        ServerCard.IsExpandable = true;
        ServerCard.IsExpanded = true;
        RefreshModelLock();
        var model = await QueryLocalModelAsync();
        if (!_wantLocal) return; // 그사이 취소했다
        if (model is { Ready: true }) StartLocal();
    }

    /// <summary>이 PC에서 서버를 띄운다 (모델이 없으면 받기 시작). 원격 서버 연결(토큰·ID)은 지운다.</summary>
    private void StartLocal()
    {
        if (_controller.ServerLockReason() is { } reason)
        {
            _serverNotice = reason;
            RefreshModelLock();
            return;
        }
        _wantLocal = false;
        _localModelKey = null; // 받기 시작하면 남은 양이 바뀐다
        _controller.UseServer(null, null, null, null);
    }

    private void CancelLocal()
    {
        _wantLocal = false;
        RefreshModelLock();
    }

    /// <summary>"그만 받기": 이 PC의 서버를 멈추고 고르기로 돌아간다. 받은 만큼은 남아 다음에 이어 받는다.</summary>
    private void StopLocal()
    {
        if (_controller.ServerLockReason() is { } reason)
        {
            _controller.ShowInfo("지금은 멈출 수 없음", reason);
            return;
        }
        _localModelKey = null;
        _controller.StopLocal();
    }

    private string LocalModelKey => $"{Settings.Server.Model}|{Settings.Server.Device}";

    private async Task<LocalModelStatus?> QueryLocalModelAsync()
    {
        if (_localModelKey == LocalModelKey) return _localModel;
        if (_queryingModel) return null;
        _queryingModel = true;
        try
        {
            var key = LocalModelKey;
            _localModel = await ServerHost.QueryLocalModelAsync(Settings.Server);
            _localModelKey = key;
        }
        finally
        {
            _queryingModel = false;
        }
        RefreshModelLock();
        return _localModel;
    }

    private ServerChoiceDialog? _choiceDialog;

    /// <summary>
    /// 원격 서버도 이 PC도 고르지 않았으면 "어디서 받아쓸까요?"를 띄운다 (처음 실행, 또는 고르지 않은 채 설정 창을 열 때).
    /// "그만 받기"처럼 이 창에서 고르기 전으로 돌아간 경우에는 띄우지 않는다 (서버 카드에서 고른다).
    /// </summary>
    public void PromptServerChoice()
    {
        if (!ServerOff || _wantRemote || _wantLocal || _choiceDialog is not null || !IsVisible) return;
        var dialog = _choiceDialog = new ServerChoiceDialog(Paper.SystemIsDark()) { Owner = this };
        RenderLocalModel();
        Dim.Visibility = Visibility.Visible; // 뒤의 설정 창은 어둡게: 먼저 고를 것은 대화 상자
        try
        {
            dialog.ShowDialog();
        }
        finally
        {
            Dim.Visibility = Visibility.Collapsed;
            _choiceDialog = null;
        }
        switch (dialog.Choice)
        {
            case ServerChoice.Local:
                StartLocal();
                break;
            case ServerChoice.Remote:
                SelectServerKind(remote: true);
                OnServerKindChanged(); // 서버 찾기를 펼치고 한 번 찾는다
                ServerCard.BringIntoView();
                SearchButton.Focus();
                break;
        }
    }

    /// <summary>고르기 대화 상자와 받기 확인 줄에 이 PC에 받을 크기를 보인다 (모르면 확인한다).</summary>
    private void RenderLocalModel()
    {
        if (_localModelKey != LocalModelKey) _ = QueryLocalModelAsync();
        var known = _localModelKey == LocalModelKey;
        var m = _localModel;
        string model = Settings.Server.Model;
        string size = !known ? "크기 확인 중"
            : m is null ? "크기를 확인하지 못함"
            : $"{m.DownloadBytes / 1e9:0.0}GB";
        bool ready = known && m is { Ready: true };
        _choiceDialog?.SetLocal(ready
            ? $"모델 {model}이 이미 이 PC에 있습니다. 바로 시작합니다."
            : $"모델 {model}을 이 PC로 받습니다 ({size}, 처음 한 번).");
        LocalConfirmText.Text = ready
            ? $"모델 {model}이 이미 이 PC에 있습니다."
            : $"이 PC에서 받아쓰려면 모델 {model}을 받아야 합니다 ({size}). 받는 동안은 받아쓸 수 없습니다.";
        LocalConfirmButton.Content = ready ? "시작" : "받기";
    }

    private void ConnectManual()
    {
        var uri = ServerDiscovery.ParseAddress(ManualAddress.Text);
        if (uri is null)
        {
            ManualAddress.Focus();
            ManualAddress.SelectAll();
            SetHint(ServerSearchHint, "주소 형식이 잘못됐습니다", HintTone.Error);
            return;
        }
        BeginPairing(uri, uri.Host);
    }

    private void BeginPairing(Uri baseUri, string name)
    {
        _pairCts?.Cancel();
        _pairTarget = (baseUri, name);
        PairTitle.Text = $"페어링 · {name}";
        PairPanel.Visibility = Visibility.Visible;
        ShowPairHint("");
        _normalizingCode = true;
        CodeInput.Text = "";
        _normalizingCode = false;
        RenderCode();
        Dispatcher.BeginInvoke(() =>
        {
            PairPanel.BringIntoView();
            CodeInput.Focus();
        });
    }

    private void ClosePairing()
    {
        _pairCts?.Cancel();
        _pairCts = null;
        _pairTarget = null;
        PairPanel.Visibility = Visibility.Collapsed;
    }

    private void OnCodeChanged()
    {
        if (_normalizingCode) return;
        // 붙여넣기는 PreviewTextInput을 거치지 않으므로 여기서 숫자만 남긴다 ("123 456"도 받는다)
        var digits = new string([.. CodeInput.Text.Where(char.IsAsciiDigit).Take(CodeLength)]);
        if (digits != CodeInput.Text)
        {
            _normalizingCode = true;
            CodeInput.Text = digits;
            CodeInput.CaretIndex = digits.Length;
            _normalizingCode = false;
        }
        RenderCode();
        if (digits.Length == CodeLength && !_pairing) Pair(digits);
        else if (digits.Length > 0) ShowPairHint("");
    }

    private async void Pair(string code)
    {
        if (_pairTarget is not { } target) return;
        if (_controller.ServerLockReason() is { } reason)
        {
            ShowPairHint(reason, error: true);
            return;
        }
        _pairCts?.Cancel();
        var cts = _pairCts = new CancellationTokenSource();
        _pairing = true;
        CodeInput.IsReadOnly = true;
        ShowPairHint("페어링하는 중…");
        try
        {
            var result = await _controller.PairAsync(target.BaseUri, code, cts.Token);
            if (cts.IsCancellationRequested) return;
            Log.Info($"페어링 완료: {result.ServerName ?? target.Name} ({target.BaseUri})");
            _controller.UseServer(target.BaseUri.GetLeftPart(UriPartial.Authority), result.Token, result.ServerId,
                result.ServerName ?? target.Name, result.DeviceId);
            ServerCard.IsExpanded = false; // 연결했으니 접는다 (찾기도 멈춘다)
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            if (cts.IsCancellationRequested) return;
            Log.Warn($"페어링 실패: {ex.Message}");
            ShowPairHint(ex is ServerRejectedException ? WithoutStatus(ex.Message) : TranscriptionClient.DescribeError(ex), error: true);
            _normalizingCode = true;
            CodeInput.Text = "";
            _normalizingCode = false;
            RenderCode();
        }
        finally
        {
            _pairing = false;
            CodeInput.IsReadOnly = false;
            if (PairPanel.Visibility == Visibility.Visible) CodeInput.Focus();
        }
    }

    /// <summary>"코드가 틀렸습니다 (4번 남음). (403)" → 끝의 상태 코드를 뺀다.</summary>
    private static string WithoutStatus(string message) => TrailingStatus().Replace(message, "");

    [GeneratedRegex(@"\s*\(\d{3}\)$")]
    private static partial Regex TrailingStatus();

    private void ShowPairHint(string text, bool error = false)
    {
        SetHint(PairHint, text, error ? HintTone.Error : HintTone.Normal);
    }

    /// <summary>코드 6자리를 타자기 키로 그린다. 입력 칸에 포커스가 있으면 다음 칸 테를 빨갛게.</summary>
    private void RenderCode()
    {
        CodeCaps.Children.Clear();
        var text = CodeInput.Text;
        bool focused = CodeInput.IsKeyboardFocused;
        for (int i = 0; i < CodeLength; i++)
        {
            var cap = new Border
            {
                Style = Res("Keycap"),
                MinWidth = 46,
                Width = 46,
                Height = 46,
                CornerRadius = new CornerRadius(23),
                Margin = new Thickness(i == CodeLength / 2 ? 18 : i == 0 ? 0 : 8, 0, 0, 0),
                Child = new TextBlock
                {
                    Style = Res("KeycapText"),
                    Margin = new Thickness(0),
                    Text = i < text.Length ? text[i].ToString() : "",
                },
            };
            if (focused && i == Math.Min(text.Length, CodeLength - 1) && !_pairing)
                cap.SetResourceReference(Border.BorderBrushProperty, "Ribbon");
            else if (i >= text.Length)
                cap.SetResourceReference(Border.BorderBrushProperty, "InkFaint");
            CodeCaps.Children.Add(cap);
        }
    }

    /// <summary>Esc: 페어링 → 페어링 전의 "원격 서버" 고르기 → 펼친 서버 찾기 → 창 순서로 닫는다.</summary>
    private bool HandleServerEscape()
    {
        if (PairPanel.Visibility == Visibility.Visible)
        {
            ClosePairing();
            return true;
        }
        if (_wantLocal)
        {
            CancelLocal();
            return true;
        }
        // 원격을 골라 놓고 페어링 전이면 고르기를 취소하고 이 PC로 (실제 설정은 그대로였다)
        if (_wantRemote)
        {
            _wantRemote = false;
            RefreshModelLock(); // 모델 카드(페어링 전에는 고르지 못함)와 서버 카드를 함께
            return true;
        }
        if (ServerCard.IsExpanded)
        {
            ServerCard.IsExpanded = false;
            return true;
        }
        return false;
    }

    private void StopServerPicker()
    {
        _searchCts?.Cancel();
        _pairCts?.Cancel();
    }
}
