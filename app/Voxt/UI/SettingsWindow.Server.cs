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
    private static readonly TimeSpan SearchPause = TimeSpan.FromSeconds(8);

    private readonly Dictionary<string, DiscoveredServer> _found = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _searchCts;
    private CancellationTokenSource? _pairCts;
    private (Uri BaseUri, string Name)? _pairTarget;
    private bool _searching;
    private bool _pairing;
    private bool _normalizingCode;

    private void InitServerPicker()
    {
        ServerPickButton.Checked += (_, _) => OpenServerPicker();
        ServerPickButton.Unchecked += (_, _) => CloseServerPicker();
        ServerStatusLine.MouseLeftButtonUp += (_, _) =>
        {
            ServerPickButton.IsChecked = true;
            ServerCard.BringIntoView();
        };
        UseLocalButton.Click += (_, _) => UseLocal();
        ManualButton.Click += (_, _) => ConnectManual();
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

    /// <summary>지금 연결 상태를 카드에 보여 준다. 설정·서버 상태가 바뀔 때마다 불린다.</summary>
    private void RefreshServerCard()
    {
        var s = Settings.Server;
        bool remote = !string.IsNullOrWhiteSpace(s.Url);
        ServerCard.Description = remote
            ? $"{(string.IsNullOrWhiteSpace(s.Name) ? "원격 서버" : s.Name)} · {HostOf(s.Url!)} · {ConnectionText()}"
            : "이 PC에서 실행합니다";
        UseLocalButton.IsEnabled = remote;
        UseLocalButton.Content = remote ? "사용" : "사용 중";
        if (ServerPicker.Visibility == Visibility.Visible) RenderServerList();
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

    private async void OpenServerPicker()
    {
        ServerPicker.Visibility = Visibility.Visible;
        ServerPickButton.Content = "닫기";
        _found.Clear();
        _searchCts?.Cancel();
        var cts = _searchCts = new CancellationTokenSource();
        RenderServerList();
        // 창을 열어 두는 동안 계속 찾는다 (서버를 방금 켰어도 곧 나타나게)
        while (!cts.IsCancellationRequested)
        {
            _searching = true;
            UpdateSearchHint();
            try
            {
                await ServerDiscovery.BrowseAsync(SearchDuration, server => Dispatcher.BeginInvoke(() =>
                {
                    if (cts.IsCancellationRequested) return;
                    _found[server.Instance] = server;
                    RenderServerList();
                }), cts.Token);
                _searching = false;
                UpdateSearchHint();
                await Task.Delay(SearchPause, cts.Token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Log.Warn($"서버 찾기 오류: {ex.Message}");
                _searching = false;
                UpdateSearchHint();
                break;
            }
        }
    }

    private void CloseServerPicker()
    {
        _searchCts?.Cancel();
        _searchCts = null;
        ClosePairing();
        ServerPicker.Visibility = Visibility.Collapsed;
        ServerPickButton.Content = "바꾸기";
    }

    private void UpdateSearchHint()
    {
        ServerSearchHint.Text = _found.Count > 0 ? $"{_found.Count}대" + (_searching ? " · 찾는 중…" : "")
            : _searching ? "찾는 중…" : "찾지 못함";
    }

    private void RenderServerList()
    {
        ServerList.Children.Clear();
        UpdateSearchHint();
        if (_found.Count == 0)
        {
            ServerList.Children.Add(new TextBlock
            {
                Style = (Style)FindResource("Caption"),
                Margin = new Thickness(52, 4, 18, 12),
                Text = _searching
                    ? "같은 네트워크에서 voxt 서버를 찾고 있습니다."
                    : "찾은 서버가 없습니다. 서버가 켜져 있고 이 PC와 같은 공유기에 연결돼 있는지 확인하세요.",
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

    private void UseLocal()
    {
        if (_controller.ServerLockReason() is { } reason)
        {
            ServerSearchHint.Text = reason;
            return;
        }
        _controller.UseServer(null, null, null, null);
        ServerPickButton.IsChecked = false;
    }

    private void ConnectManual()
    {
        var uri = ServerDiscovery.ParseAddress(ManualAddress.Text);
        if (uri is null)
        {
            ManualAddress.Focus();
            ManualAddress.SelectAll();
            ServerSearchHint.Text = "주소 형식이 잘못됐습니다";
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
                result.ServerName ?? target.Name);
            ServerPickButton.IsChecked = false;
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
        PairHint.Text = text;
        if (error) PairHint.SetResourceReference(ForegroundProperty, "SystemFillColorCriticalBrush");
        else PairHint.ClearValue(ForegroundProperty);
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

    /// <summary>Esc: 페어링 → 서버 목록 → 창 순서로 닫는다.</summary>
    private bool HandleServerEscape()
    {
        if (PairPanel.Visibility == Visibility.Visible)
        {
            ClosePairing();
            return true;
        }
        if (ServerPicker.Visibility == Visibility.Visible)
        {
            ServerPickButton.IsChecked = false;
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
