using Carrij.Input;
using Carrij.Client;

namespace Carrij;

/// <summary>각 플랫폼이 받아쓰기와 앱 실행에 필요한 구현과 환경 정보를 묶어 전달한다.</summary>
public sealed record CarrijPlatform(
    IAppPaths Paths, IUiDispatcher Dispatcher, IOverlay Overlay, ITrayStatus Tray,
    IAudioRecorder Recorder, IMicrophones Microphones, ITextOutput Output,
    IServerProcessLauncher ServerLauncher, IServerBrowser ServerBrowser,
    Func<HotkeyStateMachine, Action<HotkeyAction, string?>, IHotkeySource> CreateHotkeySource,
    Func<int, bool>? IsKeyPhysicallyDown, Version? AppVersion, TimeProvider? Time = null,
    PlatformConventions? Conventions = null,
    Func<IReadOnlyList<HotkeyPermission>>? MissingHotkeyPermissions = null,
    Func<bool>? HotkeyPermissionsStale = null, Action? RestartApp = null, IFirewall? Firewall = null);

/// <summary>트레이와 창을 만들기 전에 설정을 한 번 읽고 표시 언어를 정한다.</summary>
public sealed record StartupSettings(AppSettings Settings, bool IsFirstRun, string? Error)
{
    public static StartupSettings Load(IAppPaths paths, Func<string?> systemLanguage, bool isMac)
    {
        // 처음 실행(설정 파일 없음): 트레이 아이콘은 숨겨진 칸에 들어가기 쉬워 실행된 줄 모르므로 설정 창을 연다 (설계 §7.2)
        bool first = !File.Exists(paths.SettingsFile);
        var settings = SettingsStore.LoadDeferred(paths.SettingsFile, out var error);
        UiText.Initialize(settings.UiLanguage == "system" ? systemLanguage() : null, settings.UiLanguage, isMac);
        if (error is not null) Log.Warn(error(new KoreanText(isMac)));
        return new(settings, first, error?.Invoke(UiText.Current));
    }
}

/// <summary>설정을 읽고 받아쓰기 서비스를 구성해 서버와 단축키, 업데이트 확인을 관리한다.</summary>
public sealed class CarrijApp : IDisposable
{
    private readonly TranscriptionClient _client;
    private readonly ServerHost _server;
    private readonly ServerDiscovery _discovery;
    private readonly HotkeyStateMachine _machine;
    private readonly string? _settingsError;
    private ITimer? _updateTimer;
    private string? _notifiedVersion;
    private string? _notifiedServerVersion;

    public CarrijPlatform Platform { get; }
    public SettingsService Settings { get; }
    public DictationService Dictation { get; }
    public Updater Updater { get; }
    public IHotkeySource? Hook { get; private set; }

    /// <summary>운영체제 권한이 없어 훅을 켜지 못했으면 그 예외 (시작할 때 설정 창을 열지 정한다).</summary>
    public HotkeyPermissionException? HookPermission { get; private set; }

    /// <summary>
    /// 훅을 켜지 못했을 때 아직 허용되지 않은 권한 (설정 창이 권한마다 줄을 보인다). 지금 상태를 다시 묻고,
    /// 물을 수 없으면 실패할 때의 목록. 훅이 켜져 있으면 비어 있다.
    /// </summary>
    public IReadOnlyList<HotkeyPermission> MissingHotkeyPermissions() =>
        Hook is not null || HookPermission is null ? []
            : Platform.MissingHotkeyPermissions?.Invoke() ?? HookPermission.Missing;
    public bool IsFirstRun { get; }

    public CarrijApp(CarrijPlatform platform, StartupSettings startup)
    {
        Platform = platform;
        var paths = platform.Paths;
        IsFirstRun = startup.IsFirstRun;
        var settings = startup.Settings;
        var settingsError = startup.Error;
        Hotkey hotkey;
        try
        {
            hotkey = Hotkey.Parse(settings.Hotkey, platform.Conventions);
        }
        catch (FormatException ex)
        {
            Log.Warn($"단축키 설정 오류, 기본값 사용: {ex.Message}");
            settingsError ??= UiText.Current.ShortcutError(ex.Message);
            hotkey = Hotkey.Parse(new AppSettings().Hotkey, platform.Conventions);
        }

        _settingsError = settingsError;
        _client = new TranscriptionClient();
        var discovery = _discovery = new ServerDiscovery(Platform.ServerBrowser);
        _server = new ServerHost(settings.Server, _client, Platform.ServerLauncher, discovery);
        Settings = new SettingsService(settings, paths.SettingsFile, TimeSpan.FromMilliseconds(400), Platform.Dispatcher, Platform.Time);
        Settings.SaveFailed += error =>
            Platform.Overlay.ShowStatus(OverlayKind.Warning, UiText.Current.SaveWarning, error, TimeSpan.FromSeconds(6));
        _machine = new HotkeyStateMachine(hotkey, settings.HoldThresholdMs, Platform.IsKeyPhysicallyDown);
        Dictation = new DictationService(Settings, _machine, hotkey, _server, discovery, _client,
            Platform.Recorder, Platform.Microphones, Platform.Output, Platform.Overlay, Platform.Tray,
            Platform.Dispatcher, Platform.Time, platform.Conventions, platform.Firewall);
        Updater = new Updater(Platform.Dispatcher, Platform.AppVersion);
        Updater.Changed += OnUpdateChanged;
        Dictation.ServerStatusChanged += OnServerStatusChanged;
    }

    public void Start()
    {
        var settings = Settings.Current;
        Platform.Tray.SetStatus(UiText.Current.ServerStarting);

        _server.StatusChanged += status => Platform.Dispatcher.Post(() => Dictation.OnServerStatus(status));
        _server.ExternalAddressChanged += url => Platform.Dispatcher.Post(() => Dictation.OnExternalAddressChanged(url));
        _server.UpdateRequested += name => Platform.Dispatcher.Post(() => OnServerUpdateRequested(name));
        // 처음 실행에 이 PC에 모델이 없으면 받기 전에 묻는다: 원격 서버를 쓸 사람이 모르는 사이 수 GB를 받지 않게 (설계 §7.2).
        // 서버를 띄우지 않고 설정 창에서 "이 PC에 받기 / Carrij 서버에 연결"를 고르게 한다
        if (IsFirstRun && string.IsNullOrWhiteSpace(settings.Server.Url))
        {
            var model = Task.Run(() => ServerHost.QueryLocalModelAsync(settings.Server)).GetAwaiter().GetResult();
            if (model is { Ready: false })
            {
                Log.Info($"처음 실행: 이 PC에 모델 {model.Model}이 없어 받을지 묻습니다 ({model.DownloadBytes / 1e9:0.00}GB)");
            }
            // 모델이 있어도 이 컴퓨터가 이미 Carrij 서버면(서버와 모델 폴더를 같이 쓴다) 모델을 한 번 더 올리기 전에 묻는다.
            // 묻는 창에 "이미 서버로 쓰이고 있습니다" 안내가 뜬다
            else if (model is { Ready: true } && Task.Run(FindThisComputersServerAsync).GetAwaiter().GetResult() is { } local)
            {
                Log.Info($"처음 실행: 이 컴퓨터가 이미 Carrij 서버({local})라 이 PC에서 돌릴지 묻습니다");
            }
            else if (model is { Ready: true })
                Settings.Set(["server", "runLocal"], true, s => s.Server.RunLocal = true);
        }
        _server.Start();

        Hook = StartHook(_machine, out var hookError);
        // 실패하면 Hook이 null로 남고, 설정 창이 그 상태를 계속 보여 주며 다시 등록할 수 있게 한다
        if (hookError is not null) Platform.Overlay.ShowStatus(OverlayKind.Error, UiText.Current.HookFailed, hookError, TimeSpan.FromSeconds(8));

        if (_settingsError is not null)
            Platform.Overlay.ShowStatus(OverlayKind.Warning, UiText.Current.CheckSettings, _settingsError, TimeSpan.FromSeconds(8));

        // 새 버전 확인: 시작하고 바로(설정 창을 금방 열어도 알고 있게), 그다음은 6시간마다. 저절로 바꾸지 않고 알리기만 한다
        if (Updater.Phase != UpdatePhase.Unavailable)
        {
            _updateTimer = (Platform.Time ?? TimeProvider.System).CreateTimer(
                _ => Platform.Dispatcher.Post(async () => await Updater.CheckAsync()),
                null, TimeSpan.FromSeconds(3), TimeSpan.FromHours(6));
        }
    }

    public void OnSuspendOrLock() => Dictation.OnSuspendOrLock();

    /// <summary>키보드 훅을 건다. 실패하면 null을 돌려주고 <paramref name="error"/>에 이유를 담는다.</summary>
    /// <summary>이 컴퓨터가 이미 Carrij 서버인지: mDNS로 찾고, 못 찾으면 이 컴퓨터의 기본 포트에 직접 묻는다 (macOS 로컬 네트워크 허용 전).</summary>
    private async Task<string?> FindThisComputersServerAsync()
    {
        if (await _discovery.FindLocalAsync(TimeSpan.FromSeconds(3), CancellationToken.None) is { } local) return local.Name;
        return await ServerDiscovery.IsServerOnLoopbackAsync(TimeSpan.FromSeconds(1), CancellationToken.None)
            ? $"127.0.0.1:{ServerDiscovery.DefaultPort}" : null;
    }

    private IHotkeySource? StartHook(HotkeyStateMachine machine, out string? error)
    {
        var hook = Platform.CreateHotkeySource(machine, (action, reason) => Platform.Dispatcher.Post(() => Dictation.OnHotkey(action, reason)));
        try
        {
            hook.Start();
            error = null;
            HookPermission = null;
            return hook;
        }
        catch (Exception ex)
        {
            Log.Error("키보드 훅 설치 실패", ex);
            hook.Dispose();
            error = ex.Message;
            HookPermission = ex as HotkeyPermissionException;
            return null;
        }
    }

    /// <summary>설정 창의 "다시 등록": 훅이 없으면 다시 건다. 성공하면 null, 실패하면 이유.</summary>
    public string? RetryHook()
    {
        if (Hook is not null) return null;
        Hook = StartHook(_machine, out var error);
        // macOS는 허용한 키보드 권한 일부(⌘V 보내기 등)를 실행 중인 프로세스에 반영하지 않는다:
        // 새로 물으면 모두 허용인데 이 프로세스에는 빠진 것이 있으면 앱을 다시 시작한다 (훅이 켜졌어도 붙여넣기가 안 된다)
        if (Platform.RestartApp is { } restart && Platform.HotkeyPermissionsStale?.Invoke() == true)
        {
            Log.Info("키보드 권한이 허용됐지만 이 프로세스에는 반영되지 않아 다시 시작합니다");
            Platform.Dispatcher.Post(restart);
            return UiText.Current.PermissionsRestart;
        }
        if (Hook is not null) Log.Info("키보드 훅 다시 설치함");
        return error;
    }

    /// <summary>절전 복귀·잠금 해제: 키 상태를 초기화하고, Windows가 훅을 떼었을 수 있으니 다시 건다.</summary>
    public void OnResumeOrUnlock()
    {
        Hook?.Reinstall();
        Platform.Dispatcher.Post(() => Dictation.OnResumeOrUnlock());
    }

    /// <summary>
    /// 공유하는 서버에 다른 PC가 업데이트를 부탁했다: 알리기만 하고 새 버전을 확인한다 (설계 §6.7).
    /// 실제 업데이트는 이 PC에서 누를 때 (이 PC를 쓰는 사람이 모르는 사이 앱이 다시 시작하지 않게).
    /// </summary>
    private async void OnServerUpdateRequested(string name)
    {
        Platform.Tray.ShowNotice(UiText.Current.RequestUpdate(name),
            Updater.Phase == UpdatePhase.Unavailable
                ? UiText.Current.CannotUpdate
                : UiText.Current.UpdateBoth);
        if (Updater.Phase is UpdatePhase.Idle or UpdatePhase.UpToDate or UpdatePhase.Failed)
        {
            _notifiedVersion = null; // 확인해서 새 버전이 있으면 그 알림도 한 번 더
            await Updater.CheckAsync();
        }
    }

    /// <summary>
    /// 원격 서버가 이 앱보다 예전이면 트레이 알림을 한 번 (앱 새 버전 알림과 같다, 포커스를 가져가지 않음).
    /// 업데이트는 설정 창 맨 위 카드에서 누를 때만.
    /// </summary>
    private void OnServerStatusChanged()
    {
        if (Dictation.RemoteServerVersion is not { } server || !Client.ServerVersion.IsOlder(server, Updater.CurrentVersion)) return;
        var key = $"{Settings.Current.Server.Url}|{Client.ServerVersion.Display(server)}";
        if (key == _notifiedServerVersion) return;
        _notifiedServerVersion = key;
        var target = Client.ServerVersion.Display(Updater.ServerTarget(Updater.CurrentVersion, Updater.NewVersion));
        Platform.Tray.ShowNotice(UiText.Current.ServerUpdateNotice(target), UiText.Current.ServerUpdateNoticeText);
    }

    private void OnUpdateChanged()
    {
        // 새 버전마다 한 번만 알린다
        if (Updater is { Phase: UpdatePhase.Available, NewVersion: { } version } && version != _notifiedVersion)
        {
            _notifiedVersion = version;
            Platform.Tray.ShowNotice(UiText.Current.NewVersion(version), UiText.Current.UpdateNotice);
        }
    }

    /// <summary>설정 창의 "업데이트": 받아서, 끝나면 적용하고 다시 시작한다. 녹음·받아쓰는 중에는 하지 않는다.</summary>
    public async Task<bool> PrepareUpdateAsync()
    {
        if (Dictation.ServerLockReason() is { } reason)
        {
            Dictation.ShowInfo(UiText.Current.UpdateBlocked, reason);
            return false;
        }
        if (Updater.Phase is UpdatePhase.Available or UpdatePhase.Failed) await Updater.DownloadAsync();
        if (Updater.Phase != UpdatePhase.Ready) return false;
        if (Dictation.ServerLockReason() is not null) return false; // 받는 동안 녹음을 시작했다: 다시 누를 때 적용
        Updater.ApplyAfterExit();
        return true;
    }

    public void Dispose()
    {
        _updateTimer?.Dispose();
        Settings.Flush();
        Hook?.Dispose();
        Dictation.Dispose();
        Settings.Dispose();
        _server.Dispose();
        _client.Dispose();
    }
}
