using System.Text.Json.Nodes;
using System.Windows.Threading;
using Voxt.Audio;
using Voxt.Input;
using Voxt.Output;
using Voxt.Server;
using Voxt.UI;

namespace Voxt;

/// <summary>
/// 단축키 → 녹음 → 서버 변환 → 붙여넣기 흐름. 모든 메서드는 UI 스레드에서 불린다.
/// 녹음·변환은 한 번에 한 건만 처리한다 (상태 머신의 Busy).
/// </summary>
internal sealed class DictationController : IDisposable
{
    private readonly SettingsService _settingsService;
    private readonly AppSettings _settings;
    private readonly HotkeyStateMachine _machine;
    private Hotkey _hotkey;
    private readonly ServerHost _server;
    private readonly TranscriptionClient _client;
    private readonly AudioRecorder _recorder;
    private readonly ClipboardPaster _paster;
    private readonly OverlayWindow _overlay;
    private readonly TrayIcon _tray;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly LinkedList<HistoryItem> _history = new();

    private bool _recording;
    private bool _toggleMode;
    private long _recordingStartedAt;
    private long _requestCounter;
    private byte[]? _lastWav;
    private double _lastDuration;
    private bool _readyAnnounced;
    /// <summary>녹음 중 오버레이 문구. 평소에는 비워 그림(숨 쉬는 빨간 점)만 보인다.</summary>
    private string _recordingTitle = "";

    public DictationController(SettingsService settingsService, HotkeyStateMachine machine, Hotkey hotkey, ServerHost server,
        TranscriptionClient client, AudioRecorder recorder, ClipboardPaster paster, OverlayWindow overlay, TrayIcon tray,
        Dispatcher dispatcher)
    {
        _settingsService = settingsService;
        _settings = settingsService.Current;
        _machine = machine;
        _hotkey = hotkey;
        _server = server;
        _client = client;
        _recorder = recorder;
        _paster = paster;
        _overlay = overlay;
        _tray = tray;
        _dispatcher = dispatcher;

        _tick.Tick += (_, _) => OnTick();
        _recorder.Level += level => _dispatcher.BeginInvoke(() => { if (_recording) _overlay.SetLevel(level); });
        _recorder.Failed += message => _dispatcher.BeginInvoke(() => OnRecorderFailed(message));
        _tray.HistoryProvider = () => [.. _history];
        _tray.CanRetry = () => _lastWav is not null && _machine.Phase == HotkeyPhase.Idle;
        _tray.CopyHistoryRequested += item => ShowPasteResult(_paster.CopyOnly(item.Text, "클립보드에 복사함"));
        _tray.RetryLastRequested += () => _ = RetryLastAsync();
    }

    // ---------------- 단축키 ----------------

    public void OnHotkey(HotkeyAction action, string? reason)
    {
        Log.Info(reason is null ? $"단축키: {action}" : $"단축키: {action} ({reason})");
        switch (action)
        {
            case HotkeyAction.Start:
                BeginRecording();
                break;
            case HotkeyAction.EnterToggle:
                if (_recording)
                {
                    _toggleMode = true;
                    _overlay.ShowStatus(OverlayKind.Recording, _recordingTitle, $"{_hotkey.Display}로 끝내기 · Esc 취소");
                }
                break;
            case HotkeyAction.Stop:
                _ = FinishRecordingAsync();
                break;
            case HotkeyAction.Cancel:
                CancelRecording(reason ?? "취소됨");
                break;
            case HotkeyAction.Busy:
                _overlay.ShowStatus(OverlayKind.Working, "받아쓰는 중입니다", "끝나면 다시 눌러 주세요", TimeSpan.FromSeconds(1.5));
                break;
        }
    }

    private void BeginRecording()
    {
        var status = _server.Status;
        if (status.State != ServerState.Ready)
        {
            _machine.CancelRecording();
            var kind = status.State == ServerState.Error ? OverlayKind.Error : OverlayKind.Info;
            _overlay.ShowStatus(kind, status.State == ServerState.Error ? "서버 오류" : "모델 로딩 중", status.Message,
                TimeSpan.FromSeconds(status.State == ServerState.Error ? 4 : 2));
            return;
        }
        try
        {
            _recorder.Start(_settings.Microphone);
        }
        catch (RecorderException ex)
        {
            _machine.CancelRecording();
            Log.Warn($"녹음 시작 실패: {ex.Message}");
            _overlay.ShowStatus(OverlayKind.Error, "녹음할 수 없음", ex.Message, TimeSpan.FromSeconds(5));
            return;
        }
        _recording = true;
        _toggleMode = false;
        _recordingStartedAt = Environment.TickCount64;
        _tick.Start();
        _recordingTitle = "";
        if (_recorder.FellBackToDefault)
        {
            Log.Warn($"설정한 마이크({_settings.Microphone.Name})를 찾지 못해 기본 장치로 녹음: {_recorder.DeviceName}");
            _recordingTitle = "기본 마이크로 녹음 중";
        }
        _tray.SetState(TrayState.Recording, "녹음 중");
        _overlay.ShowStatus(OverlayKind.Recording, _recordingTitle, "0:00");
    }

    private void OnTick()
    {
        if (!_recording) return;
        double elapsed = (Environment.TickCount64 - _recordingStartedAt) / 1000.0;
        double remaining = _settings.MaxRecordingSeconds - elapsed;
        if (remaining <= 0)
        {
            if (_machine.ForceStop()) _ = FinishRecordingAsync();
            return;
        }
        var clock = TimeSpan.FromSeconds(elapsed).ToString(@"m\:ss");
        string detail = remaining <= 30 ? $"{clock} · {remaining:0}초 남음"
            : _toggleMode ? $"{clock} · {_hotkey.Display}로 끝내기" : clock;
        _overlay.SetDetail(detail);
    }

    private void CancelRecording(string reason)
    {
        if (!_recording) return;
        StopTimers();
        _recorder.Cancel();
        _tray.SetState(TrayState.Idle, StatusText());
        _overlay.ShowStatus(OverlayKind.Info, reason, autoHide: TimeSpan.FromSeconds(1.2));
    }

    private void OnRecorderFailed(string message)
    {
        if (!_recording) return;
        _machine.CancelRecording();
        StopTimers();
        _recorder.Cancel();
        Log.Warn($"녹음 중 오류: {message}");
        _tray.SetState(TrayState.Idle, StatusText());
        _overlay.ShowStatus(OverlayKind.Error, "녹음이 중단됨", message, TimeSpan.FromSeconds(5));
    }

    private async Task FinishRecordingAsync()
    {
        if (!_recording)
        {
            // 녹음 시작이 실패한 뒤 늦게 도착한 Stop
            _machine.SetIdle();
            return;
        }
        StopTimers();
        RecordedAudio audio;
        try
        {
            audio = await _recorder.StopAsync();
        }
        catch (Exception ex)
        {
            Log.Error("녹음 종료 실패", ex);
            _overlay.ShowStatus(OverlayKind.Error, "녹음을 마치지 못함", ex.Message, TimeSpan.FromSeconds(4));
            Finish();
            return;
        }

        if (audio.DurationSeconds < _settings.MinRecordingSeconds)
        {
            _overlay.ShowStatus(OverlayKind.Info, "너무 짧아서 버림", autoHide: TimeSpan.FromSeconds(1.2));
            Finish();
            return;
        }

        _tray.SetState(TrayState.Working, "받아쓰는 중");
        _overlay.ShowStatus(OverlayKind.Working, ""); // 써 내려가는 잉크 줄
        byte[] wav = await Task.Run(() => AudioConvert.ToWav16kMono(audio.Samples, audio.SampleRate));
        _lastWav = wav;
        _lastDuration = audio.DurationSeconds;
        await TranscribeAndPasteAsync(wav, audio.DurationSeconds);
    }

    private async Task RetryLastAsync()
    {
        if (_lastWav is null || !_machine.TryEnterBusy()) return;
        if (_server.Status.State != ServerState.Ready)
        {
            _overlay.ShowStatus(OverlayKind.Info, "서버가 준비되지 않음", _server.Status.Message, TimeSpan.FromSeconds(2));
            Finish();
            return;
        }
        _tray.SetState(TrayState.Working, "받아쓰는 중");
        _overlay.ShowStatus(OverlayKind.Working, "다시 받아쓰는 중");
        await TranscribeAndPasteAsync(_lastWav, _lastDuration);
    }

    /// <summary>변환하고 붙여넣는다. 끝나면 반드시 상태 머신을 Idle로 돌린다.</summary>
    private async Task TranscribeAndPasteAsync(byte[] wav, double duration)
    {
        try
        {
            var endpoint = _server.Endpoint;
            if (endpoint is null || _server.Status.State != ServerState.Ready)
            {
                _overlay.ShowStatus(OverlayKind.Error, "서버가 준비되지 않음", "트레이에서 '마지막 녹음 다시 받아쓰기'로 재시도", TimeSpan.FromSeconds(4));
                return;
            }
            string language = _settings.LanguageFor(duration);
            var timeout = TimeSpan.FromSeconds(_settings.Server.TimeoutBaseSeconds + _settings.Server.TimeoutPerAudioSecond * duration);
            long id = ++_requestCounter;

            TranscriptionResult result;
            var roundTrip = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                result = await _client.TranscribeAsync(endpoint, wav, language, _settings.TranscriptMode, id.ToString(), timeout, CancellationToken.None);
            }
            catch (TranscriptionException ex)
            {
                Log.Warn($"변환 실패 (요청 {id}): {ex.Message}");
                _overlay.ShowStatus(OverlayKind.Error, ex.TimedOut ? "받아쓰기 시간 초과" : "받아쓰기 실패",
                    $"{ex.Message} · 트레이에서 다시 받아쓰기", TimeSpan.FromSeconds(5));
                return;
            }
            if (id != _requestCounter) return; // 만료된 요청의 응답은 버린다

            Log.Info($"변환 완료 (요청 {id}): 오디오 {duration:0.0}초, 처리 {result.ProcessingMs}ms, 왕복 {roundTrip.ElapsedMilliseconds}ms, WAV {wav.Length / 1024}KB, language={language}, {result.Text.Length}자");
            var text = result.Text.Trim();
            if (text.Length == 0)
            {
                _overlay.ShowStatus(OverlayKind.Info, "인식된 말이 없음", autoHide: TimeSpan.FromSeconds(1.5));
                return;
            }
            AddHistory(text);
            ShowPasteResult(await _paster.PasteAsync(text, _settings.Paste));
        }
        catch (Exception ex)
        {
            Log.Error("변환·붙여넣기 오류", ex);
            _overlay.ShowStatus(OverlayKind.Error, "오류", ex.Message, TimeSpan.FromSeconds(5));
        }
        finally
        {
            Finish();
        }
    }

    private void ShowPasteResult(PasteResult result)
    {
        var (kind, seconds) = result.Outcome switch
        {
            PasteOutcome.Pasted => (OverlayKind.Success, 1.0),
            PasteOutcome.CopiedOnly => (OverlayKind.Warning, 3.0),
            _ => (OverlayKind.Error, 4.0),
        };
        // 붙여넣음은 빨간 펜 체크만, 나머지는 무슨 일인지 문구로 알린다
        _overlay.ShowStatus(kind, result.Outcome == PasteOutcome.Pasted ? "" : result.Message, autoHide: TimeSpan.FromSeconds(seconds));
    }

    private void AddHistory(string text)
    {
        _history.AddFirst(new HistoryItem(DateTime.Now, text));
        while (_history.Count > Math.Max(1, _settings.HistorySize)) _history.RemoveLast();
    }

    private void Finish()
    {
        _machine.SetIdle();
        _tray.SetState(TrayState.Idle, StatusText());
    }

    private void StopTimers()
    {
        _recording = false;
        _tick.Stop();
    }

    // ---------------- 트레이 설정 ----------------

    /// <summary>트레이 메뉴를 열 때의 설정 상태 (자동 실행 상태는 App이 채운다).</summary>
    public TrayMenuState GetMenuState() => new(
        IsRemote ? ServerModelName ?? "확인 중" : _settings.Server.Model,
        ModelLockReason(),
        _settings.Language,
        $"자동 감지 ({_settings.ShortClipSeconds:0.#}초 미만은 {TrayIcon.LanguageName(_settings.ShortClipLanguage)})",
        _settings.TranscriptMode,
        AutostartState.Off,
        _settings.Microphone.Id,
        SafeListMicrophones());

    public Hotkey Hotkey => _hotkey;

    /// <summary>녹음 장치 목록. 실패하면 빈 목록 (메뉴·설정 창이 열리지 않는 일이 없게).</summary>
    public static IReadOnlyList<AudioDevice> SafeListMicrophones()
    {
        try
        {
            return AudioDevices.ListCapture();
        }
        catch (Exception ex)
        {
            Log.Warn($"마이크 목록을 읽지 못함: {ex.Message}");
            return [];
        }
    }

    /// <summary>모델을 바꿀 수 없으면 그 이유.</summary>
    public string? ModelLockReason()
    {
        if (IsRemote) return "원격 서버를 쓰는 중이라 바꿀 수 없음";
        if (_recording || _machine.Phase != HotkeyPhase.Idle) return "받아쓰는 중에는 바꿀 수 없음";
        return null;
    }

    /// <summary>모델을 바꾸고 서버를 다시 시작한다. 녹음·변환 중에는 막는다.</summary>
    public void SwitchModel(string model)
    {
        if (ModelLockReason() is { } reason)
        {
            _overlay.ShowStatus(OverlayKind.Info, "모델을 바꾸지 못함", reason, TimeSpan.FromSeconds(2.5));
            return;
        }
        if (string.Equals(model, _settings.Server.Model, StringComparison.OrdinalIgnoreCase)) return;
        Log.Info($"모델 전환: {_settings.Server.Model} → {model}");
        _settingsService.Set(["server", "model"], model, s => s.Server.Model = model);
        _readyAnnounced = false; // 준비되면 다시 알린다
        _overlay.ShowStatus(OverlayKind.Working, "모델 바꾸는 중", model, TimeSpan.FromMinutes(2));
        _server.Restart();
    }

    /// <summary>서버를 바꿀 수 없는 이유. 녹음·변환 중이면 막는다 (끝나기 전에 서버가 바뀌면 결과를 잃는다).</summary>
    public string? ServerLockReason() =>
        _recording || _machine.Phase != HotkeyPhase.Idle ? "받아쓰는 중에는 바꿀 수 없음" : null;

    /// <summary>원격 서버에 페어링 코드를 보내 이 기기 토큰을 받는다 (설계 §6.7).</summary>
    public Task<PairResult> PairAsync(Uri baseUri, string code, CancellationToken ct) =>
        _client.PairAsync(baseUri, code, Environment.MachineName, ct);

    /// <summary>
    /// 연결할 서버를 바꾸고 서버 관리를 다시 시작한다. <paramref name="url"/>이 null이면 이 PC에서 실행(로컬 모드).
    /// </summary>
    public void UseServer(string? url, string? token, string? id, string? name)
    {
        Log.Info(url is null ? "서버 연결: 이 PC에서 실행" : $"서버 연결: {name ?? url} ({url})");
        _settingsService.Set(["server", "url"], url, s => s.Server.Url = url);
        _settingsService.Set(["server", "token"], token, s => s.Server.Token = token);
        _settingsService.Set(["server", "id"], id, s => s.Server.Id = id);
        _settingsService.Set(["server", "name"], name, s => s.Server.Name = name);
        _settingsService.Flush(); // 토큰을 잃지 않게 바로 저장
        _readyAnnounced = false; // 준비되면 알린다
        _server.Restart();
    }

    /// <summary>페어링한 서버를 새 주소에서 찾았을 때 저장한다 (<see cref="ServerHost.ExternalAddressChanged"/>).</summary>
    public void OnExternalAddressChanged(string url)
    {
        if (string.IsNullOrWhiteSpace(_settings.Server.Url)) return; // 그사이 로컬로 바꿨으면 무시
        _settingsService.Set(["server", "url"], url, s => s.Server.Url = url);
    }

    /// <param name="announce">트레이에서 바꿨을 때 오버레이로 알린다 (설정 창에서는 창이 보여 줌).</param>
    public void SetLanguage(string language, bool announce = true)
    {
        _settingsService.Set(["language"], language, s => s.Language = language);
        if (announce) _overlay.ShowStatus(OverlayKind.Info, $"언어: {TrayIcon.LanguageName(language)}", autoHide: TimeSpan.FromSeconds(1.5));
    }

    public void SetTranscriptMode(string mode, bool announce = true)
    {
        _settingsService.Set(["transcriptMode"], mode, s => s.TranscriptMode = mode);
        if (announce) _overlay.ShowStatus(OverlayKind.Info, $"받아쓰기 방식: {TrayIcon.ModeName(mode)}", autoHide: TimeSpan.FromSeconds(1.5));
    }

    /// <param name="device">null이면 Windows 기본 장치.</param>
    public void SetMicrophone(AudioDevice? device, bool announce = true)
    {
        var value = new JsonObject { ["id"] = device?.Id, ["name"] = device?.Name };
        _settingsService.Set(["microphone"], value, s => s.Microphone = new MicrophoneSettings { Id = device?.Id, Name = device?.Name });
        if (announce) _overlay.ShowStatus(OverlayKind.Info, $"마이크: {device?.Name ?? "Windows 기본 마이크"}", autoHide: TimeSpan.FromSeconds(1.5));
    }

    /// <summary>단축키를 바꾼다. 녹음 중이거나 쓸 수 없는 조합이면 false와 이유.</summary>
    public bool TrySetHotkey(IReadOnlyList<string> names, out string? error)
    {
        error = Hotkey.ValidateForSettings(names);
        if (error is not null) return false;
        Hotkey hotkey;
        try
        {
            hotkey = Hotkey.Parse(names);
        }
        catch (FormatException ex)
        {
            error = ex.Message;
            return false;
        }
        if (!_machine.SetHotkey(hotkey))
        {
            error = "녹음 중에는 바꿀 수 없습니다.";
            return false;
        }
        _hotkey = hotkey;
        var list = new JsonArray([.. names.Select(n => (JsonNode?)JsonValue.Create(n))]);
        _settingsService.Set(["hotkey"], list, s => s.Hotkey = [.. names]);
        Log.Info($"단축키 변경: {hotkey.Display}");
        return true;
    }

    public void SetHoldThreshold(int ms)
    {
        _machine.HoldThresholdMs = ms;
        _settingsService.Set(["holdThresholdMs"], ms, s => s.HoldThresholdMs = ms);
    }

    // ---------------- 서버와 시스템 이벤트 ----------------

    public void OnServerStatus(ServerStatus status)
    {
        if (!_recording && _machine.Phase != HotkeyPhase.Busy)
        {
            var state = status.State switch
            {
                ServerState.Ready => TrayState.Idle,
                ServerState.Error => TrayState.Error,
                _ => TrayState.Loading,
            };
            _tray.SetState(state, StatusText());
        }
        if (status.State == ServerState.Ready && !_readyAnnounced)
        {
            _readyAnnounced = true;
            _overlay.ShowStatus(OverlayKind.Success, "voxt 준비됨", $"{_hotkey.Display} 누른 채 말하기 · {ShortModel(status)}",
                TimeSpan.FromSeconds(2.5));
        }
        else if (status.State == ServerState.Error)
        {
            _overlay.ShowStatus(OverlayKind.Error, "서버 오류", status.Message, TimeSpan.FromSeconds(6));
        }
    }

    /// <summary>절전·화면 잠금: 녹음을 취소한다.</summary>
    public void OnSuspendOrLock()
    {
        if (_recording)
        {
            _machine.CancelRecording();
            CancelRecording("절전·잠금으로 녹음 취소");
        }
    }

    /// <summary>절전 복귀·잠금 해제: 놓친 key up 때문에 상태가 남지 않게 초기화한다.</summary>
    public void OnResumeOrUnlock() => _machine.Reset();

    /// <summary>서버가 준비되지 않았으면 그 상태 (설정 창 표시용), 준비됐으면 null.</summary>
    public string? ServerNotReadyText => _server.Status.State == ServerState.Ready ? null : _server.Status.Message;

    /// <summary>원격 서버를 쓰는지. 이때 모델은 서버 쪽 설정을 따른다.</summary>
    public bool IsRemote => !string.IsNullOrWhiteSpace(_settings.Server.Url);

    /// <summary>준비된 서버가 쓰는 모델의 짧은 이름 (예: "2.0", "nano"). 준비 전이면 null.</summary>
    public string? ServerModelName => _server.Status.State == ServerState.Ready ? ModelName(_server.Status) : null;

    /// <summary>설정 창 머리에 보일 서버 상태 (예: "준비됨 · 2.0, GPU", "모델 로딩 중").</summary>
    public (ServerState State, string Text) ServerSummary()
    {
        var s = _server.Status;
        return (s.State, s.State == ServerState.Ready ? $"준비됨 · {ShortModel(s)}" : s.Message);
    }

    private string StatusText()
    {
        var s = _server.Status;
        return s.State == ServerState.Ready ? $"준비됨 ({ShortModel(s)})" : s.Message;
    }

    /// <summary>예: "2.0, GPU". 외부 서버면 "2.0, GPU, 맥미니"처럼 서버 이름(없으면 "외부 서버")을 붙인다.</summary>
    private string ShortModel(ServerStatus s)
    {
        var model = ModelName(s);
        var device = s.Device is { } d && (d.StartsWith("cuda", StringComparison.OrdinalIgnoreCase) || d.StartsWith("mps", StringComparison.OrdinalIgnoreCase))
            ? "GPU" : "CPU"; // mps: Apple Silicon Mac의 원격 서버
        if (string.IsNullOrWhiteSpace(_settings.Server.Url)) return $"{model}, {device}";
        return $"{model}, {device}, {(string.IsNullOrWhiteSpace(_settings.Server.Name) ? "원격 서버" : _settings.Server.Name)}";
    }

    private static string ModelName(ServerStatus s) =>
        s.Model?.Split('/').LastOrDefault()?.Replace("cohere-transcribe-", "") ?? "?";

    public void Dispose()
    {
        _tick.Stop();
        _recorder.Dispose();
    }
}
