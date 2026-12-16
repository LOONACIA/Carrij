using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Voxt.Presentation;
using Voxt.Server;

namespace Voxt.UI;

/// <summary>
/// 설정 창의 "음성 인식 서버" (설계 §6.7): 같은 네트워크의 원격 서버를 mDNS로 찾아 보여 주고,
/// 고르면 서버 컴퓨터의 pair 명령이 보여 주는 6자리 코드로 페어링해 이 기기 전용 토큰을 받는다.
/// 또는 명령: "Mac에 새로 설치"의 설치 명령이나 코드 입력 화면의 짧은 명령을 Mac에 붙여 넣으면 코드 없이 저절로 페어링한다 (<see cref="ServerInvite"/>).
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
    private ServerViewModel Server => _viewModel.Server;

    private void InitServerPicker()
    {
        Server.PickerOpened += OpenServerPicker;
        Server.PickerClosed += CloseServerPicker;
        Server.RemoteRequested += BeginRemote;
        Server.CardRefreshed += RefreshServerList;
        ServerStatusLine.Click += (_, _) =>
        {
            if (Server.CanExpand) Server.IsExpanded = true;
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
        CopyPairPanelButton.Click += (_, _) => { if (_controller.Invite is { } i) CopyCommand(i.PairCommand, PairHint); };
        RenderCode();

        InviteButton.Click += (_, _) =>
        {
            var invite = _controller.StartInvite();
            _inviteOpen = true;
            CopyCommand(invite.InstallCommand(_inviteModel), InviteHint);
            Dispatcher.BeginInvoke(() => InvitePanel.BringIntoView());
        };
        CopyInstallButton.Click += (_, _) => { if (_controller.Invite is { } i) CopyCommand(i.InstallCommand(_inviteModel), InviteHint); };
        // 서버가 쓸 모델: 명령의 VOXT_MODEL. 기본은 2.0 (Mac은 GPU로 돌려 넉넉하다)
        Segments.Select(InviteModelSegments, _inviteModel);
        Segments.Wire(InviteModelSegments, model => { _inviteModel = model; RenderInvite(); }, () => false);
        CopyPairButton.Click += (_, _) => { if (_controller.Invite is { } i) CopyCommand(i.PairCommand, InviteHint); };
        InviteCancelButton.Click += (_, _) =>
        {
            _inviteOpen = false;
            if (_pairTarget is null) _controller.CancelInvite(); // 코드 입력 화면이 열려 있으면 그쪽 명령은 계속 기다린다
            RenderInvite();
        };
        _controller.InviteChanged += OnInviteChanged;
        _inviteTimer.Tick += (_, _) => RenderInvite();
        RenderInvite();
    }

    private readonly System.Windows.Threading.DispatcherTimer _inviteTimer = new() { Interval = TimeSpan.FromSeconds(10) };

    private void OnInviteChanged()
    {
        RenderInvite();
        if (_controller.Invite is null && _controller.LastInviteServer is not null)
        {
            _inviteOpen = false;
            if (_pairTarget is not null) ClosePairing();
            Server.ServerNotice = null;
            Server.IsExpanded = false; // 연결했으니 접는다 (페어링과 같게)
            RefreshModelLock();
        }
    }

    /// <summary>
    /// 명령으로 연결. "명령 복사"를 눌렀으면 설치 명령 두 줄과 남은 시간을, 아니면 "Mac에 새로 설치" 줄을 보인다.
    /// 코드 입력 화면이 열려 있으면 그 화면에도 같은 비밀값의 짧은 명령을 보인다.
    /// </summary>
    private void RenderInvite()
    {
        var invite = _controller.Invite;
        if (invite is null) _inviteOpen = false;
        InviteRow.Visibility = _inviteOpen ? Visibility.Collapsed : Visibility.Visible;
        InvitePanel.Visibility = _inviteOpen ? Visibility.Visible : Visibility.Collapsed;
        PairPanelCommandText.Text = invite?.PairCommand ?? "";
        if (invite is null)
        {
            _inviteTimer.Stop();
            return;
        }
        InstallCommandText.Text = invite.InstallCommand(_inviteModel);
        PairCommandText.Text = invite.PairCommand;
        var left = Math.Max(1, (int)Math.Ceiling((invite.Expires - DateTime.UtcNow).TotalMinutes));
        if (!_inviteTimer.IsEnabled) _inviteTimer.Start();
        if (!_inviteCopied && _inviteOpen) SetHint(InviteHint, $"이 PC가 서버를 기다리는 중… {left}분 남음", HintTone.Normal, announce: false);
    }

    /// <summary>"명령 복사"로 설치 명령 칸을 펼쳤는지 (코드 입력 화면만 열려 기다리는 것과 구분).</summary>
    private bool _inviteOpen;

    private bool _inviteCopied;
    private string _inviteModel = "2.0";

    private void CopyCommand(string command, TextBlock hint)
    {
        try
        {
            Clipboard.SetText(command);
            _inviteCopied = true;
            SetHint(hint, "복사했습니다", HintTone.Normal);
            // 잠시 뒤 기다리는 중으로 되돌린다
            Dispatcher.InvokeAsync(async () =>
            {
                await Task.Delay(2000);
                _inviteCopied = false;
                RenderInvite();
            });
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            SetHint(hint, "클립보드를 쓸 수 없습니다. 위의 명령을 직접 골라 복사하세요", HintTone.Error);
        }
    }

    private void RefreshServerList()
    {
        var s = Settings.Server;
        bool remote = _controller.IsRemote;
        // 서버 상태는 모델을 받는 동안 0.5초마다 바뀐다. 목록을 매번 새로 만들면 누르려던 "연결" 단추와 키보드 포커스가 사라지므로
        // 목록에 보이는 것(고른 서버와 그 연결 상태)이 바뀔 때만 다시 그린다
        var listKey = $"{s.Url}|{s.Id}|{(remote ? Server.ConnectionText() : "")}|{_controller.IsRevoked}";
        if (Server.IsExpanded && listKey != _renderedListKey) RenderServerList();
    }

    private string? _renderedListKey;

    // ---------------- 찾기 ----------------

    /// <summary>서버 찾기를 펼쳤을 때: 지난번에 찾은 목록을 보여 준다. 찾기는 "찾기" 단추로만 한다.</summary>
    private void OpenServerPicker() => RenderServerList();

    private void CloseServerPicker()
    {
        _reconnectCts?.Cancel();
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
            await _controller.Discovery.BrowseAsync(SearchDuration, server => Dispatcher.BeginInvoke(() =>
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
        _renderedListKey = $"{Settings.Server.Url}|{Settings.Server.Id}|{(_controller.IsRemote ? Server.ConnectionText() : "")}|{_controller.IsRevoked}";
        ServerList.Children.Clear();
        UpdateSearchHint();
        // 지금 쓰는 서버가 찾은 목록에 없으면(주소로 연결했거나 아직 못 찾음) 맨 위에 따로 보인다: 연결 끊기가 늘 보이게
        if (_controller.IsRemote && !_found.Values.Any(IsCurrent) && ServerDiscovery.ParseAddress(Settings.Server.Url!) is { } currentUri)
        {
            var s = Settings.Server;
            var name = string.IsNullOrWhiteSpace(s.Name) ? "원격 서버" : s.Name;
            ServerList.Children.Add(new SettingCard
            {
                Style = Res("InnerRow"),
                Header = name,
                Description = $"{ServerViewModel.HostOf(s.Url!)} · {Server.ConnectionText()}",
                Content = ServerButton(true, currentUri, name, s.Id),
            });
        }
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
            var button = ServerButton(current, server.BaseUri, server.Name, server.Id);
            var parts = new List<string>();
            if (server.Model is { } model) parts.Add(model);
            parts.Add(server.Address.ToString());
            if (current) parts.Add(Server.ConnectionText());
            ServerList.Children.Add(new SettingCard
            {
                Style = Res("InnerRow"),
                Header = server.Name,
                Description = string.Join(" · ", parts),
                Content = button,
            });
        }
    }

    private bool _confirmDisconnect;

    /// <summary>
    /// 서버 줄의 단추. 지금 쓰는 서버는 "연결 끊기"(한 번 더 눌러 확인), 서버가 이 PC의 연결을 해제했으면 "다시 페어링".
    /// 그 밖에는 "연결": 기억한 토큰으로 먼저 붙어 본다.
    /// </summary>
    private Button ServerButton(bool current, Uri baseUri, string name, string? serverId)
    {
        bool revoked = current && _controller.IsRevoked;
        var button = new Button
        {
            Style = Res("InkButton"),
            Content = !current ? "연결" : revoked ? "다시 페어링" : _confirmDisconnect ? "정말 끊기" : "연결 끊기",
            MinWidth = 70,
        };
        if (current && !revoked)
        {
            AutomationProperties.SetHelpText(button, "서버에서 이 PC의 페어링을 지우고 연결을 끊습니다. 다시 쓰려면 페어링해야 합니다");
            if (_confirmDisconnect) button.SetResourceReference(ForegroundProperty, "Danger");
        }
        button.Click += (_, _) =>
        {
            if (!current) ConnectTo(baseUri, name, serverId);
            else if (revoked) BeginPairing(baseUri, name);
            else Disconnect();
        };
        return button;
    }

    /// <summary>"연결 끊기": 첫 번째 누름은 "정말 끊기"로 바꾸기만, 두 번째에 끊는다 (다시 쓰려면 페어링해야 하므로).</summary>
    private async void Disconnect()
    {
        if (_controller.ServerLockReason() is { } reason)
        {
            SetHint(ServerSearchHint, reason, HintTone.Error);
            return;
        }
        if (!_confirmDisconnect)
        {
            _confirmDisconnect = true;
            RenderServerList();
            return;
        }
        _confirmDisconnect = false;
        var name = string.IsNullOrWhiteSpace(Settings.Server.Name) ? "원격 서버" : Settings.Server.Name;
        var outcome = await _controller.DisconnectAsync(CancellationToken.None);
        Server.WantRemote = true; // 서버 찾기를 펼친 채로 두어 다른 서버를 고르거나 다시 연결할 수 있게
        Server.ServerNotice = outcome switch
        {
            UnpairOutcome.Removed => $"{name}와 연결을 끊었습니다 · 서버를 골라 페어링하면 다시 연결됩니다",
            UnpairOutcome.Outdated => $"이 PC에서 {name}의 연결을 지웠습니다 · 예전 서버라 서버 목록에는 남아 있습니다 (Mac에서 pair --remove)",
            _ => $"{name}에 닿지 못해 이 PC에서만 연결을 지웠습니다 · 서버 목록에서 지우려면 Mac에서 pair --remove",
        };
        RefreshModelLock();
        RenderServerList();
        SetHint(ServerSearchHint, "연결을 끊었습니다", HintTone.Normal);
    }

    private bool IsCurrent(DiscoveredServer server)
    {
        var s = Settings.Server;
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
    private async void BeginRemote()
    {
        if (Settings.Server.Remembered is { } r && await TryReconnectAsync(null, r.Name ?? "이전 서버")) return;
        if (!_searching) SearchServers();
    }

    /// <summary>목록이나 주소 칸에서 "연결": 기억해 둔 그 서버면 토큰으로 먼저 붙고, 처음이거나 연결이 해제됐을 때만 페어링한다.</summary>
    private async void ConnectTo(Uri baseUri, string name, string? serverId)
    {
        if (Remembers(baseUri, serverId) && await TryReconnectAsync(baseUri, name)) return;
        BeginPairing(baseUri, name);
    }

    private bool Remembers(Uri baseUri, string? serverId)
    {
        if (Settings.Server.Remembered is not { Token.Length: > 0 } r) return false;
        if (!string.IsNullOrEmpty(r.Id) && serverId is not null) return string.Equals(r.Id, serverId, StringComparison.OrdinalIgnoreCase);
        return r.Url is not null && string.Equals(ServerViewModel.HostOf(r.Url), ServerViewModel.HostOf(baseUri.ToString()), StringComparison.OrdinalIgnoreCase);
    }

    private async Task<bool> TryReconnectAsync(Uri? baseUri, string name)
    {
        if (_controller.ServerLockReason() is { } reason)
        {
            SetHint(ServerSearchHint, reason, HintTone.Error);
            return false;
        }
        _reconnectCts?.Cancel();
        var cts = _reconnectCts = new CancellationTokenSource();
        SetHint(ServerSearchHint, $"{name}에 다시 연결하는 중…", HintTone.Normal);
        bool hadToken = Settings.Server.Remembered is not null;
        bool ok;
        try
        {
            ok = await _controller.ReconnectRememberedAsync(baseUri, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return true; // 창을 닫았거나 접었다: 더 하지 않는다
        }
        if (cts.IsCancellationRequested) return true;
        if (ok)
        {
            SetHint(ServerSearchHint, "", HintTone.Normal, announce: false);
            Server.IsExpanded = false; // 연결했으니 접는다
            return true;
        }
        // 기억이 지워졌으면 서버가 이 PC의 연결을 끊은 것: 페어링으로 넘어간다
        SetHint(ServerSearchHint, hadToken && Settings.Server.Remembered is null
            ? "서버에서 이 PC의 연결이 해제돼 다시 페어링해야 합니다" : "", HintTone.Normal);
        return false;
    }

    public void PromptServerChoice()
    {
        if (!IsVisible || Server.PromptServerChoice(this) != ServerChoice.Remote) return;
        ServerCard.BringIntoView();
        SearchButton.Focus();
    }

    void IDialogs.ShowServerChoice(ServerChoiceViewModel choice)
    {
        var dialog = CreateServerChoiceDialog(choice, Paper.SystemIsDark());
        dialog.Owner = this;

        void UpdateText(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(choice.Model20Text)) dialog.SetModelText("2.0", choice.Model20Text);
            if (e.PropertyName == nameof(choice.ModelNanoText)) dialog.SetModelText("nano", choice.ModelNanoText);
        }

        choice.PropertyChanged += UpdateText;
        Dim.Visibility = Visibility.Visible;
        try
        {
            dialog.ShowDialog();
            choice.Choice = dialog.Choice;
            choice.Model = dialog.Model;
        }
        finally
        {
            Dim.Visibility = Visibility.Collapsed;
            choice.PropertyChanged -= UpdateText;
        }
    }

    internal static ServerChoiceDialog CreateServerChoiceDialog(ServerChoiceViewModel choice, bool dark)
    {
        var dialog = new ServerChoiceDialog(dark, choice.Recommended);
        dialog.SetModelText("2.0", choice.Model20Text);
        dialog.SetModelText("nano", choice.ModelNanoText);
        return dialog;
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
        ConnectTo(uri, uri.Host, null);
    }

    private void BeginPairing(Uri baseUri, string name)
    {
        _pairCts?.Cancel();
        _pairTarget = (baseUri, name);
        PairTitle.Text = $"{name}와 연결";
        PairPanel.Visibility = Visibility.Visible;
        ShowPairHint("");
        // 코드 대신 붙여 넣을 짧은 명령: 같은 비밀값을 이 서버에 계속 보내 본다 (찾기에 안 보이는 주소여도)
        _controller.StartInvite(baseUri, name);
        RenderInvite();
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
        if (!_inviteOpen) _controller.CancelInvite(); // 코드 입력 화면이 연 명령은 함께 거둔다 (설치 명령 칸이 열려 있으면 둔다)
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
            Server.IsExpanded = false; // 연결했으니 접는다 (찾기도 멈춘다)
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            if (cts.IsCancellationRequested) return;
            Log.Warn($"페어링 실패: {ex.Message}");
            ShowPairHint(ex is ServerRejectedException ? Messages.WithoutStatus(ex.Message) : TranscriptionClient.DescribeError(ex), error: true);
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
        return Server.HandleServerEscape();
    }

    private void StopServerPicker()
    {
        Server.PickerOpened -= OpenServerPicker;
        Server.PickerClosed -= CloseServerPicker;
        Server.RemoteRequested -= BeginRemote;
        Server.CardRefreshed -= RefreshServerList;
        _confirmDisconnect = false;
        _reconnectCts?.Cancel();
        _searchCts?.Cancel();
        _pairCts?.Cancel();
        // 명령으로 연결은 창을 닫아도 계속 기다린다 (컨트롤러가 가진다). 창은 알림만 뗀다
        _controller.InviteChanged -= OnInviteChanged;
        _inviteTimer.Stop();
    }
}
