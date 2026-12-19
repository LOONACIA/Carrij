using System.Text.Json.Nodes;
using Carrij.Audio;
using Carrij.Input;
using Carrij.Output;
using Carrij.Client;

namespace Carrij;

/// <summary>
/// 단축키 → 녹음 → 서버 변환 → 붙여넣기 흐름. 모든 메서드는 UI 스레드에서 불린다.
/// 녹음·변환은 한 번에 한 건만 처리한다 (상태 머신의 Busy).
/// </summary>
public sealed class DictationService : IDisposable
{
    private readonly SettingsService _settingsService;
    private readonly AppSettings _settings;
    private readonly HotkeyStateMachine _machine;
    private Hotkey _hotkey;
    private readonly ServerHost _server;
    private readonly ServerDiscovery _discovery;
    private readonly TranscriptionClient _client;
    private readonly IAudioRecorder _recorder;
    private readonly IMicrophones _microphones;
    private readonly ITextOutput _output;
    private readonly IOverlay _overlay;
    private readonly ITrayStatus _tray;
    private readonly IUiDispatcher _dispatcher;
    private readonly PlatformConventions _conventions;
    private readonly IFirewall? _firewall;
    private readonly TimeProvider _time;
    private readonly ITimer _tick;
    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(200);

    private bool _recording;
    private bool _toggleMode;
    private long _recordingStartedAt;
    private long _requestCounter;
    private bool _readyAnnounced;
    /// <summary>녹음 중 오버레이 문구. 평소에는 비워 그림(숨 쉬는 빨간 점)만 보인다.</summary>
    private string _recordingTitle = "";

    public DictationService(SettingsService settingsService, HotkeyStateMachine machine, Hotkey hotkey, ServerHost server,
        ServerDiscovery discovery, TranscriptionClient client, IAudioRecorder recorder, IMicrophones microphones, ITextOutput output,
        IOverlay overlay, ITrayStatus tray, IUiDispatcher dispatcher, TimeProvider? time = null,
        PlatformConventions? conventions = null, IFirewall? firewall = null)
    {
        _firewall = firewall;
        _settingsService = settingsService;
        _settings = settingsService.Current;
        _machine = machine;
        _hotkey = hotkey;
        _server = server;
        _discovery = discovery;
        _client = client;
        _recorder = recorder;
        _microphones = microphones;
        _output = output;
        _overlay = overlay;
        _tray = tray;
        _dispatcher = dispatcher;

        _conventions = conventions ?? PlatformConventions.Windows;
        _time = time ?? TimeProvider.System;
        _tick = _time.CreateTimer(_ => _dispatcher.Post(OnTick), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _recorder.Level += level => _dispatcher.Post(() => { if (_recording) _overlay.SetLevel(level); });
        _recorder.Failed += message => _dispatcher.Post(() => OnRecorderFailed(message));
    }

    public ServerDiscovery Discovery => _discovery;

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
                    _overlay.ShowStatus(OverlayKind.Recording, _recordingTitle, UiText.Current.StopOrCancel(_hotkey.Display));
                }
                break;
            case HotkeyAction.Stop:
                _ = FinishRecordingAsync();
                break;
            case HotkeyAction.Cancel:
                CancelRecording(reason ?? UiText.Current.Canceled);
                break;
            case HotkeyAction.Busy:
                _overlay.ShowStatus(OverlayKind.Working, UiText.Current.Working, UiText.Current.WaitToRetry, TimeSpan.FromSeconds(1.5));
                break;
        }
    }

    private void BeginRecording()
    {
        var status = _server.Status;
        if (status.State == ServerState.Off)
        {
            _machine.CancelRecording();
            _overlay.ShowStatus(OverlayKind.Info, UiText.Current.ChooseFirst, UiText.Current.ChooseInSettings,
                TimeSpan.FromSeconds(4));
            return;
        }
        if (status.State != ServerState.Ready)
        {
            _machine.CancelRecording();
            var kind = status.State == ServerState.Error ? OverlayKind.Error : OverlayKind.Info;
            _overlay.ShowStatus(kind, status.State == ServerState.Error ? UiText.Current.ServerError : UiText.Current.ModelLoading, status.Message,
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
            _overlay.ShowStatus(OverlayKind.Error, UiText.Current.CannotRecord, ex.Message, TimeSpan.FromSeconds(5));
            return;
        }
        _recording = true;
        _toggleMode = false;
        _recordingStartedAt = _time.GetTimestamp();
        _tick.Change(TickInterval, TickInterval);
        _recordingTitle = "";
        if (_recorder.FellBackToDefault)
        {
            Log.Warn($"설정한 마이크({_settings.Microphone.Name})를 찾지 못해 기본 장치로 녹음: {_recorder.DeviceName}");
            _recordingTitle = UiText.Current.RecordingDefault;
        }
        _tray.SetStatus(UiText.Current.Recording);
        _overlay.ShowStatus(OverlayKind.Recording, _recordingTitle, "0:00");
    }

    private void OnTick()
    {
        if (!_recording) return;
        double elapsed = _time.GetElapsedTime(_recordingStartedAt).TotalSeconds;
        double remaining = _settings.MaxRecordingSeconds - elapsed;
        if (remaining <= 0)
        {
            if (_machine.ForceStop()) _ = FinishRecordingAsync();
            return;
        }
        var clock = TimeSpan.FromSeconds(elapsed).ToString(@"m\:ss");
        string detail = remaining <= 30 ? UiText.Current.TimeLeft(clock, remaining)
            : _toggleMode ? UiText.Current.StopRecording(clock, _hotkey.Display) : clock;
        _overlay.SetDetail(detail);
    }

    private void CancelRecording(string reason)
    {
        if (!_recording) return;
        StopTimers();
        _recorder.Cancel();
        ShowIdleTray();
        _overlay.ShowStatus(OverlayKind.Info, reason, autoHide: TimeSpan.FromSeconds(1.2));
    }

    private void OnRecorderFailed(string message)
    {
        if (!_recording) return;
        _machine.CancelRecording();
        StopTimers();
        _recorder.Cancel();
        Log.Warn($"녹음 중 오류: {message}");
        ShowIdleTray();
        _overlay.ShowStatus(OverlayKind.Error, UiText.Current.Interrupted, message, TimeSpan.FromSeconds(5));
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
            _overlay.ShowStatus(OverlayKind.Error, UiText.Current.StopFailed, ex.Message, TimeSpan.FromSeconds(4));
            Finish();
            return;
        }

        if (audio.DurationSeconds < _settings.MinRecordingSeconds)
        {
            _overlay.ShowStatus(OverlayKind.Info, UiText.Current.TooShort, autoHide: TimeSpan.FromSeconds(1.2));
            Finish();
            return;
        }

        _tray.SetStatus(UiText.Current.Transcribing);
        _overlay.ShowStatus(OverlayKind.Working, ""); // 써 내려가는 잉크 줄
        byte[] wav = await Task.Run(() => AudioConvert.ToWav16kMono(audio.Samples, audio.SampleRate));
        await TranscribeAndPasteAsync(wav, audio.DurationSeconds);
    }

    /// <summary>변환하고 붙여넣는다. 끝나면 반드시 상태 머신을 Idle로 돌린다.</summary>
    private async Task TranscribeAndPasteAsync(byte[] wav, double duration)
    {
        try
        {
            var endpoint = _server.Endpoint;
            if (endpoint is null || _server.Status.State != ServerState.Ready)
            {
                _overlay.ShowStatus(OverlayKind.Error, UiText.Current.ServerNotReady, UiText.Current.TryLater, TimeSpan.FromSeconds(4));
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
                _overlay.ShowStatus(OverlayKind.Error, ex.TimedOut ? UiText.Current.TimedOut : UiText.Current.TranscriptionFailed,
                    ex.Unauthorized ? UiText.Current.PairAgain : UiText.Current.TryAgain(ex.Message),
                    TimeSpan.FromSeconds(ex.Unauthorized ? 8 : 5));
                return;
            }
            if (id != _requestCounter) return; // 만료된 요청의 응답은 버린다

            Log.Info($"변환 완료 (요청 {id}): 오디오 {duration:0.0}초, 처리 {result.ProcessingMs}ms, 왕복 {roundTrip.ElapsedMilliseconds}ms, WAV {wav.Length / 1024}KB, language={language}, {result.Text.Length}자");
            var text = result.Text.Trim();
            if (text.Length == 0)
            {
                _overlay.ShowStatus(OverlayKind.Info, UiText.Current.NoSpeech, autoHide: TimeSpan.FromSeconds(1.5));
                return;
            }
            ShowPasteResult(await _output.PasteAsync(text, _settings.Paste));
        }
        catch (Exception ex)
        {
            Log.Error("변환·붙여넣기 오류", ex);
            _overlay.ShowStatus(OverlayKind.Error, UiText.Current.Error, ex.Message, TimeSpan.FromSeconds(5));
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

    private void Finish()
    {
        _machine.SetIdle();
        ShowIdleTray();
    }

    /// <summary>작업이 없을 때의 트레이 글자: 서버 상태 (작업 중에 서버가 끊겼어도 "녹음 중"으로 남지 않게).</summary>
    private void ShowIdleTray() => _tray.SetStatus(StatusText());

    private void StopTimers()
    {
        _recording = false;
        _tick.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public Hotkey Hotkey => _hotkey;

    /// <summary>녹음 장치 목록. 실패하면 빈 목록 (메뉴·설정 창이 열리지 않는 일이 없게).</summary>
    public IReadOnlyList<AudioDevice> SafeListMicrophones()
    {
        try
        {
            return _microphones.ListCapture();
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
        if (_recording || _machine.Phase != HotkeyPhase.Idle) return UiText.Current.DictationLocked;
        return null;
    }

    /// <summary>모델을 바꾸고 서버를 다시 시작한다. 녹음·변환 중에는 막는다.</summary>
    public void SwitchModel(string model)
    {
        if (ModelLockReason() is { } reason)
        {
            _overlay.ShowStatus(OverlayKind.Info, UiText.Current.ModelChangeFailed, reason, TimeSpan.FromSeconds(2.5));
            return;
        }
        if (string.Equals(model, _settings.Server.Model, StringComparison.OrdinalIgnoreCase)) return;
        if (IsRemote) return; // 원격 서버의 모델은 SetRemoteModelAsync로 (이 PC의 서버를 다시 띄우지 않는다)
        Log.Info($"모델 전환: {_settings.Server.Model} → {model}");
        _settingsService.Set(["server", "model"], model, s => s.Server.Model = model);
        if (!_settings.Server.RunLocal) return; // 서버를 고르기 전: 받을 모델만 바꾼다 (설정 창이 크기를 다시 보인다)
        _readyAnnounced = false; // 준비되면 다시 알린다
        _overlay.ShowStatus(OverlayKind.Working, UiText.Current.Switching, model, TimeSpan.FromMinutes(2));
        _server.Restart();
    }

    /// <summary>
    /// 이 PC의 서버가 인코더를 돌릴 곳(auto, cpu)을 바꾸고 서버를 다시 시작한다. 그 장치에 맞는 인코더가 없으면 서버가 받는다 (설계 §4.1).
    /// 녹음·변환 중에는 막고, 원격 서버를 쓰는 동안은 그 서버가 정하므로 바꾸지 않는다.
    /// </summary>
    public void SwitchDevice(string device)
    {
        if (ModelLockReason() is { } reason)
        {
            _overlay.ShowStatus(OverlayKind.Info, UiText.Current.ModelChangeFailed, reason, TimeSpan.FromSeconds(2.5));
            return;
        }
        if (string.Equals(device, _settings.Server.Device, StringComparison.OrdinalIgnoreCase) || IsRemote) return;
        Log.Info($"실행 장치 전환: {_settings.Server.Device} → {device}");
        _settingsService.Set(["server", "device"], device, s => s.Server.Device = device);
        if (!_settings.Server.RunLocal) return; // 서버를 고르기 전: 다음에 띄울 때 쓴다
        _readyAnnounced = false; // 준비되면 다시 알린다
        _overlay.ShowStatus(OverlayKind.Working, UiText.Current.SwitchingDevice,
            device == "cpu" ? UiText.Current.Cpu : UiText.Current.Auto, TimeSpan.FromMinutes(2));
        _server.Restart();
    }

    // ---- 원격 서버의 모델, 받은 모델 지우기 (설계 §6.7) ----

    private ServerEndpoint? RemoteEndpoint()
    {
        if (IsSharing) return _server.Endpoint; // 공유하는 이 PC의 서버도 모델은 서버가 정한다 (설계 §6.7)
        if (!IsRemote) return null;
        if (_server.Endpoint is { } current) return current;
        return ServerDiscovery.ParseAddress(_settings.Server.Url!) is { } uri ? new ServerEndpoint(uri, _settings.Server.Token) : null;
    }

    /// <summary>원격 서버가 쓸 모델을 바꾼다 (그 서버를 쓰는 모든 PC에 적용). 서버가 받고 불러오는 동안은 "로딩 중"으로 보인다.</summary>
    public async Task SetRemoteModelAsync(string model, CancellationToken ct)
    {
        var endpoint = RemoteEndpoint() ?? throw new InvalidOperationException(UiText.Current.NotRemote);
        Log.Info($"원격 서버의 모델 바꾸기: {model}");
        await _client.SetModelAsync(endpoint, model, ct);
        _readyAnnounced = false; // 준비되면 다시 알린다
    }

    /// <summary>받아 둔 모델: 원격이면 그 서버에, 아니면 이 PC에 (서버 실행 파일로) 묻는다. Current는 지금 쓰는 모델 (지울 수 없음).</summary>
    public async Task<InstalledModels?> ListModelsAsync(CancellationToken ct)
    {
        if (RemoteEndpoint() is { } endpoint) return await _client.ListModelsAsync(endpoint, ct);
        var local = await ServerHost.QueryLocalModelAsync(_settings.Server, ct);
        return local is null ? null : new InstalledModels(_settings.Server.RunLocal ? _settings.Server.Model : null, local.Installed);
    }

    public async Task DeleteModelAsync(string model, CancellationToken ct)
    {
        if (RemoteEndpoint() is { } endpoint)
        {
            await _client.DeleteModelAsync(endpoint, model, ct);
            return;
        }
        if (_settings.Server.RunLocal && string.Equals(model, _settings.Server.Model, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(UiText.Current.ModelInUse);
        await ServerHost.DeleteLocalModelAsync(_settings.Server, model);
    }

    /// <summary>이 PC에 받을 모델만 정한다 (서버는 다시 띄우지 않음). 원격을 쓰는 중이거나 아직 고르기 전에 받기 확인에서 고를 때.</summary>
    public void ChooseLocalModel(string model)
    {
        if (string.Equals(model, _settings.Server.Model, StringComparison.OrdinalIgnoreCase)) return;
        _settingsService.Set(["server", "model"], model, s => s.Server.Model = model);
    }

    /// <summary>서버를 바꿀 수 없는 이유. 녹음·변환 중이면 막는다 (끝나기 전에 서버가 바뀌면 결과를 잃는다).</summary>
    public string? ServerLockReason() =>
        _recording || _machine.Phase != HotkeyPhase.Idle ? UiText.Current.DictationLocked : null;

    /// <summary>
    /// 기억해 둔 원격 서버에 저장된 토큰으로 다시 붙어 본다 (코드 없이). 서버가 토큰을 받으면 연결하고 true.
    /// 서버가 이 PC를 목록에서 지웠으면(401) 기억을 지우고 false: 그때만 페어링한다.
    /// </summary>
    /// <param name="baseUri">찾은 주소 (기억한 주소에서 바뀌었을 수 있다). null이면 기억한 주소.</param>
    public async Task<bool> ReconnectRememberedAsync(Uri? baseUri, CancellationToken ct)
    {
        if (_settings.Server.Remembered is not { Token: { Length: > 0 } token } r) return false;
        var uri = baseUri ?? (r.Url is { } u ? ServerDiscovery.ParseAddress(u) : null);
        if (uri is null) return false;
        ServerHealth health;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(5));
            health = await _client.GetHealthAsync(new ServerEndpoint(uri, token), cts.Token, remote: true);
        }
        catch (ServerRejectedException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            Log.Info($"기억한 원격 서버가 이 PC의 토큰을 받지 않음 (연결 해제됨): {r.Name ?? r.Url}");
            ServerConnection.Forget(_settingsService);
            return false;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
        {
            if (ct.IsCancellationRequested) throw;
            Log.Info($"기억한 원격 서버에 다시 붙지 못함: {r.Name ?? r.Url}: {ex.Message}");
            return false;
        }
        Log.Info($"기억한 원격 서버에 코드 없이 다시 연결: {r.Name ?? r.Url} ({uri})");
        UseServer(uri.GetLeftPart(UriPartial.Authority), token, r.Id ?? health.ServerId, r.Name ?? health.ServerName);
        return true;
    }

    /// <summary>원격 서버에 페어링 코드를 보내 이 기기 토큰을 받는다 (설계 §6.7).</summary>
    public Task<PairResult> PairAsync(Uri baseUri, string code, CancellationToken ct) =>
        _client.PairAsync(baseUri, code, Environment.MachineName, _settings.Server.DeviceId, ct);

    /// <summary>
    /// 명령으로 연결하기(<see cref="ServerInvite"/>)를 기다리는 중이면 그것. 설정 창을 닫아도 계속 기다린다
    /// (Mac에서 설치가 끝나기까지 몇 분 걸린다).
    /// </summary>
    public ServerInvite? Invite { get; private set; }

    /// <summary>명령으로 연결하기가 시작·끝났을 때. 끝났으면 <see cref="LastInviteServer"/>에 연결한 서버 이름 (만료·취소면 null).</summary>
    public event Action? InviteChanged;

    public string? LastInviteServer { get; private set; }

    /// <summary>비밀값을 만들어 기다리기 시작한다. 기다리는 중이면 그것을 그대로 (명령을 다시 복사해도 같은 값).</summary>
    /// <param name="target">코드 입력 화면을 연 서버: 찾기에 보이지 않아도 이 주소에는 매번 보내 본다.</param>
    public ServerInvite StartInvite(Uri? target = null)
    {
        if (Invite is { Expired: false } current)
        {
            if (target is not null) current.AddTarget(target);
            return current;
        }
        Invite?.Cancel();
        var invite = Invite = new ServerInvite(PairAsync, ct => _discovery.BrowseAsync(ServerInvite.SearchDuration, null, ct));
        if (target is not null) invite.AddTarget(target);
        LastInviteServer = null;
        Log.Info("명령으로 연결: 기다리기 시작");
        InviteChanged?.Invoke();
        _ = RunInviteAsync(invite);
        return invite;
    }

    public void CancelInvite()
    {
        if (Invite is null) return;
        Invite.Cancel();
        Invite = null;
        LastInviteServer = null; // 취소를 "연결됨"으로 읽지 않게
        Log.Info("명령으로 연결: 취소");
        InviteChanged?.Invoke();
    }

    private async Task RunInviteAsync(ServerInvite invite)
    {
        var paired = await invite.RunAsync();
        if (Invite != invite) return; // 취소했거나 새로 시작했다
        if (paired is { } p)
        {
            // 토큰은 이미 받았다. 받아쓰는 중이면 끝난 뒤에 바꾼다 (녹음 중 서버를 바꾸지 않게)
            while (ServerLockReason() is not null) await Task.Delay(500);
            var name = p.Result.ServerName;
            Log.Info($"명령으로 연결: 페어링 완료: {name} ({p.BaseUri})");
            UseServer(p.BaseUri.GetLeftPart(UriPartial.Authority), p.Result.Token, p.Result.ServerId, name, p.Result.DeviceId);
            LastInviteServer = name;
            _tray.ShowNotice(UiText.Current.RemoteConnected, UiText.Current.TranscribeOn(name));
        }
        else Log.Info("명령으로 연결: 만료");
        Invite = null;
        InviteChanged?.Invoke();
    }

    /// <summary>
    /// 연결할 서버를 바꾸고 서버 관리를 다시 시작한다. <paramref name="url"/>이 null이면 이 PC에서 실행(로컬 모드).
    /// </summary>
    /// <param name="deviceId">페어링에서 받은 이 기기 ID. null이면 저장된 값을 그대로 둔다.</param>
    public void UseServer(string? url, string? token, string? id, string? name, string? deviceId = null)
    {
        Log.Info(url is null ? "서버 연결: 이 PC에서 실행" : $"서버 연결: {name ?? url} ({url})");
        ServerConnection.Connect(_settingsService, url, token, id, name, deviceId); // 원격 → 이 PC면 원격 연결은 기억해 둔다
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
        if (announce) _overlay.ShowStatus(OverlayKind.Info, UiText.Current.LanguageChanged(DisplayNames.LanguageName(language)), autoHide: TimeSpan.FromSeconds(1.5));
    }

    public void SetTranscriptMode(string mode, bool announce = true)
    {
        _settingsService.Set(["transcriptMode"], mode, s => s.TranscriptMode = mode);
        if (announce) _overlay.ShowStatus(OverlayKind.Info, UiText.Current.ModeChanged(DisplayNames.ModeName(mode)), autoHide: TimeSpan.FromSeconds(1.5));
    }

    /// <param name="device">null이면 Windows 기본 장치.</param>
    public void SetMicrophone(AudioDevice? device, bool announce = true)
    {
        var value = new JsonObject { ["id"] = device?.Id, ["name"] = device?.Name };
        _settingsService.Set(["microphone"], value, s => s.Microphone = new MicrophoneSettings { Id = device?.Id, Name = device?.Name });
        if (announce) _overlay.ShowStatus(OverlayKind.Info, UiText.Current.MicChanged(device?.Name ?? UiText.Current.DefaultMicrophone), autoHide: TimeSpan.FromSeconds(1.5));
    }

    /// <summary>단축키를 바꾼다. 녹음 중이거나 쓸 수 없는 조합이면 false와 이유.</summary>
    public bool TrySetHotkey(IReadOnlyList<string> names, out string? error)
    {
        error = Hotkey.ValidateForSettings(names, _conventions);
        if (error is not null) return false;
        Hotkey hotkey;
        try
        {
            hotkey = Hotkey.Parse(names, _conventions);
        }
        catch (FormatException ex)
        {
            error = ex.Message;
            return false;
        }
        if (!_machine.SetHotkey(hotkey))
        {
            error = UiText.Current.RecordingLocked;
            return false;
        }
        _hotkey = hotkey;
        names = names.Select(Hotkey.StandardName).ToArray();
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

    public event Action? ServerStatusChanged;

    public void OnServerStatus(ServerStatus status)
    {
        // 공유하는 동안 다른 PC가 바꾼 모델을 이 PC의 설정에도 옮겨 적는다: 공유를 꺼도 같은 모델로 뜨게 (설계 §6.7)
        if (IsSharing && status.State == ServerState.Ready && DisplayNames.ModelAlias(status.Model) is { } alias
            && !string.Equals(alias, _settings.Server.Model, StringComparison.OrdinalIgnoreCase))
        {
            Log.Info($"공유하는 서버의 모델이 바뀜: {_settings.Server.Model} → {alias}");
            _settingsService.Set(["server", "model"], alias, s => s.Server.Model = alias);
        }
        UpdateServerIndicators(status);
        ServerStatusChanged?.Invoke();
    }

    private void UpdateServerIndicators(ServerStatus status)
    {
        // 녹음·받아쓰는 중에는 트레이와 오버레이가 그 작업을 보이고 있다. 끝나면 ShowIdleTray()가 서버 상태로 되돌린다.
        // 오버레이를 서버 알림으로 덮으면 녹음이 계속되는데 끝난 것처럼 보인다 (받아쓰기가 실패하면 그때 알린다)
        if (_recording || _machine.Phase == HotkeyPhase.Busy) return;
        ShowIdleTray();
        if (status.State == ServerState.Ready && !_readyAnnounced)
        {
            _readyAnnounced = true;
            _overlay.ShowStatus(OverlayKind.Success, UiText.Current.AppReady, UiText.Current.HoldToTalk(_hotkey.Display, DisplayNames.ShortModel(status.Model, status.Device, _settings.Server.Url, _settings.Server.Name)),
                TimeSpan.FromSeconds(2.5));
        }
        else if (status.State == ServerState.Error)
        {
            _overlay.ShowStatus(OverlayKind.Error, UiText.Current.ServerError, status.Message, TimeSpan.FromSeconds(6));
        }
    }

    /// <summary>절전·화면 잠금: 녹음을 취소한다.</summary>
    public void OnSuspendOrLock()
    {
        if (_recording)
        {
            _machine.CancelRecording();
            CancelRecording(UiText.Current.SleepCancel);
        }
    }

    /// <summary>절전 복귀·잠금 해제: 놓친 key up 때문에 상태가 남지 않게 초기화한다.</summary>
    public void OnResumeOrUnlock() => _machine.Reset();

    /// <summary>서버가 준비되지 않았으면 그 상태 (설정 창 표시용), 준비됐으면 null.</summary>
    public string? ServerNotReadyText => _server.Status.State == ServerState.Ready ? null : _server.Status.Message;

    /// <summary>이 PC의 서버를 다시 시작한다 (설정 창의 "서버 다시 시작"). 준비되면 다시 알린다.</summary>
    public void RestartServer()
    {
        _readyAnnounced = false;
        _server.Restart();
    }

    /// <summary>원격 서버가 이 PC의 토큰을 받지 않는다 (서버에서 연결을 해제함).</summary>
    public bool IsRevoked => IsRemote && _server.Status.Revoked;

    /// <summary>
    /// "연결 끊기": 원격 서버에서 이 PC의 페어링을 지우고(되면) 이 PC의 주소·토큰도 지워 고르기 전 상태로.
    /// 돌려주는 값은 서버 쪽 결과: Removed(지움·이미 해제), Unreachable(서버에 닿지 못해 이 PC에서만 잊음).
    /// </summary>
    public async Task<UnpairOutcome> DisconnectAsync(CancellationToken ct)
    {
        if (RemoteEndpoint() is not { } endpoint) return UnpairOutcome.Removed;
        var name = _settings.Server.Name ?? _settings.Server.Url;
        UnpairOutcome outcome;
        try
        {
            await _client.UnpairAsync(endpoint, ct);
            outcome = UnpairOutcome.Removed;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Log.Warn($"원격 서버에서 페어링을 지우지 못함 ({name}): {TranscriptionClient.DescribeError(ex)}");
            outcome = UnpairOutcome.Unreachable;
        }
        Log.Info($"원격 서버 연결 끊기: {name} ({outcome})");
        ServerConnection.Disconnect(_settingsService);
        _readyAnnounced = false;
        _server.Restart();
        return outcome;
    }

    /// <summary>연결한 원격 서버의 버전 (<c>/health</c>). 이 PC의 서버거나, 연결이 안 됐으면 null.</summary>
    public string? RemoteServerVersion => IsRemote ? _server.Status.Version : null;

    /// <summary>원격 서버를 어떻게 업데이트하는지: self, app, manual.</summary>
    public string? RemoteServerUpdateMode => IsRemote ? _server.Status.UpdateMode : null;

    /// <summary>원격 서버가 스스로 최신 릴리스로 업데이트하게 한다 (설계 §6.7). 다시 시작해 준비되면 다시 알린다.</summary>
    public async Task<ServerUpdateResult> UpdateRemoteServerAsync(CancellationToken ct)
    {
        var endpoint = RemoteEndpoint() ?? throw new InvalidOperationException(UiText.Current.NotRemote);
        Log.Info($"원격 서버 업데이트 요청 (지금 {RemoteServerVersion ?? "?"})");
        var result = await _client.UpdateServerAsync(endpoint, ct);
        Log.Info($"원격 서버 업데이트: {result}");
        if (result == ServerUpdateResult.Updating) _readyAnnounced = false;
        return result;
    }

    /// <summary>"그만 받기": 이 PC의 서버를 멈추고 고르기 전 상태로. 받다 만 모델 파일은 남아 다음에 이어 받는다.</summary>
    public void StopLocal()
    {
        if (IsRemote) return;
        // 원격 서버에서 이 PC로 바꿨다가 그만두면 그 원격 서버로 되돌린다
        if (_settings.Server.Remembered is { } previous && ServerConnection.RestoreRemembered(_settingsService))
        {
            Log.Info($"이 PC 서버 멈춤 (모델 받기 그만) → 이전 원격 서버로: {previous.Name ?? previous.Url}");
            _readyAnnounced = false;
            _server.Restart();
            return;
        }
        Log.Info("이 PC 서버 멈춤 (모델 받기 그만)");
        _settingsService.Set(["server", "runLocal"], false, s => s.Server.RunLocal = false);
        _settingsService.Flush();
        _server.Restart();
    }

    /// <summary>이 PC의 서버가 모델 파일을 받는 중인지.</summary>
    public bool IsDownloadingModel => _server.Status.Downloading;

    /// <summary>녹음 중인지 (받아쓰는 중은 아님).</summary>
    public bool IsRecording => _recording;

    /// <summary>설정 창에서 한 일이 왜 안 됐는지 오버레이로 잠깐 알린다.</summary>
    public void ShowInfo(string title, string detail) =>
        _overlay.ShowStatus(OverlayKind.Info, title, detail, TimeSpan.FromSeconds(2.5));

    // ---------------- 이 PC의 서버를 공유 (설계 §6.7 "Windows PC가 서버를 공유") ----------------

    /// <summary>이 운영체제에서 공유할 수 있는지 (방화벽을 열 수 있어야 한다: 지금은 Windows만).</summary>
    public bool CanShare => _firewall is not null;

    /// <summary>지금 연결된 "공용" 네트워크의 이름. 공유해도 이 네트워크의 다른 PC는 닿지 못한다.</summary>
    public IReadOnlyList<string> PublicNetworks() => _firewall?.PublicNetworks() ?? [];

    /// <summary>이 PC의 서버를 같은 네트워크에 나눠 주는 중인지 (켜 두었고, 이 PC에서 서버를 띄우는 중).</summary>
    public bool IsSharing => !IsRemote && _settings.Server.RunLocal && _settings.Server.Share;

    /// <summary>
    /// 공유를 켜거나 끈다: 방화벽(관리자 확인), 서버가 처음 쓸 모델을 맞추고 서버를 다시 띄운다.
    /// 켜다가 관리자 확인을 취소하면 켜지 않고 false. 끌 때 방화벽 규칙을 지우지 못해도 공유는 끈다.
    /// </summary>
    public async Task<bool> SetShareAsync(bool on)
    {
        if (_firewall is null || on == _settings.Server.Share) return on == _settings.Server.Share;
        if (ServerLockReason() is { } reason)
        {
            ShowInfo(UiText.Current.ShareChangeFailed, reason);
            return false;
        }
        if (on)
        {
            if (!await _firewall.AllowAsync(ServerHost.SharePort))
            {
                Log.Info("공유: 방화벽을 열지 못해 켜지 않음");
                return false;
            }
            try
            {
                // 원격 서버는 상태 폴더의 모델을 --model보다 앞에 쓴다: 예전에 공유하며 고른 모델 대신 지금 모델로
                await ServerHost.SetSharedModelAsync(_settings.Server, _settings.Server.Model);
            }
            catch (Exception ex)
            {
                Log.Warn($"공유: 처음 쓸 모델을 정하지 못함: {ex.Message}");
            }
        }
        Log.Info($"이 PC의 서버 공유 {(on ? "켬" : "끔")}");
        _settingsService.Set(["server", "share"], on, s => s.Server.Share = on);
        _settingsService.Flush();
        if (_settings.Server.RunLocal && !IsRemote)
        {
            _readyAnnounced = false;
            _server.Restart();
        }
        if (!on && !await _firewall.RemoveAsync(ServerHost.SharePort)) Log.Info("공유: 방화벽 규칙은 남겨 둠 (관리자 확인 취소)");
        return true;
    }

    /// <summary>원격 서버를 쓰는지. 이때 모델은 서버 쪽 설정을 따른다.</summary>
    public bool IsRemote => !string.IsNullOrWhiteSpace(_settings.Server.Url);

    /// <summary>준비된 서버가 쓰는 모델의 짧은 이름 (예: "2.0", "nano"). 준비 전이면 null.</summary>
    public string? ServerModelName => _server.Status.State == ServerState.Ready ? DisplayNames.ModelName(_server.Status.Model) : null;

    /// <summary>준비된 서버가 쓰는 모델의 별칭 (2.0·nano, 설정 창 모델 칸의 값). 준비 전이거나 모르는 모델이면 null.</summary>
    public string? ServerModelAlias => _server.Status is { State: ServerState.Ready } status
        ? DisplayNames.ModelAlias(status.Model)
        : null;

    /// <summary>설정 창 머리에 보일 서버 상태 (예: "준비됨 · 2.0, GPU", "모델 로딩 중").</summary>
    public (ServerState State, string Text) ServerSummary()
    {
        var s = _server.Status;
        return (s.State, s.State == ServerState.Ready ? UiText.Current.ReadyStatus(DisplayNames.ShortModel(s.Model, s.Device, _settings.Server.Url, _settings.Server.Name)) : s.Message);
    }

    private string StatusText()
    {
        var s = _server.Status;
        return s.State == ServerState.Ready ? UiText.Current.ReadyTip(DisplayNames.ShortModel(s.Model, s.Device, _settings.Server.Url, _settings.Server.Name)) : s.Message;
    }

    public void Dispose()
    {
        _tick.Dispose();
        Invite?.Cancel();
        _recorder.Dispose();
    }
}

public enum UnpairOutcome { Removed, Unreachable }
