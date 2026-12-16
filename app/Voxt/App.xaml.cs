using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Voxt.Audio;
using Voxt.Input;
using Voxt.Output;
using Voxt.Platform;
using Voxt.Server;
using Voxt.UI;

namespace Voxt;

public partial class App : Application
{
    private const string ShowSettingsEventName = @"Local\voxt-show-settings";

    private readonly IAppPaths _paths = new WindowsAppPaths();
    private Mutex? _singleInstance;
    private EventWaitHandle? _showSettingsSignal;
    private RegisteredWaitHandle? _showSettingsWait;
    private TranscriptionClient? _client;
    private ServerHost? _server;
    private KeyboardHook? _hook;
    private HotkeyStateMachine? _machine;
    private ClipboardPaster? _paster;
    private OverlayWindow? _overlay;
    private TrayIcon? _tray;
    private DictationController? _controller;
    private SettingsService? _settingsService;
    private SettingsWindow? _settingsWindow;
    private Autostart? _autostart;
    private Updater? _updater;
    private DispatcherTimer? _updateTimer;
    private string? _notifiedVersion;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _singleInstance = new Mutex(true, @"Local\voxt-single-instance", out bool created);
        if (!created)
        {
            // 이미 실행 중인 voxt에 설정 창을 열라고 알린다 (voxt.exe를 다시 실행하면 설정 창이 뜬다)
            try
            {
                using var signal = EventWaitHandle.OpenExisting(ShowSettingsEventName);
                signal.Set();
            }
            catch (Exception ex) when (ex is WaitHandleCannotBeOpenedException or UnauthorizedAccessException)
            {
                MessageBox.Show("voxt가 이미 실행 중입니다. 트레이 아이콘을 확인하세요.", "voxt", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            _singleInstance.Dispose();
            _singleInstance = null;
            Shutdown();
            return;
        }

        Log.Init(_paths.LogDirectory);
        Log.Info($"voxt 시작 (v{typeof(App).Assembly.GetName().Version})");
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("처리되지 않은 UI 오류", args.Exception);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log.Error("처리되지 않은 오류", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("관찰되지 않은 작업 오류", args.Exception);
            args.SetObserved();
        };

        // 처음 실행(설정 파일 없음): 트레이 아이콘은 숨겨진 칸에 들어가기 쉬워 실행된 줄 모르므로 설정 창을 연다 (설계 §7.2)
        bool firstRun = !File.Exists(_paths.SettingsFile);
        var settings = SettingsStore.Load(_paths.SettingsFile, out var settingsError);
        if (settingsError is not null) Log.Warn(settingsError);
        Hotkey hotkey;
        try
        {
            hotkey = Hotkey.Parse(settings.Hotkey);
        }
        catch (FormatException ex)
        {
            Log.Warn($"단축키 설정 오류, 기본값 사용: {ex.Message}");
            settingsError ??= $"단축키 설정 오류: {ex.Message}";
            hotkey = Hotkey.Default;
        }

        _overlay = new OverlayWindow();
        _tray = new TrayIcon();
        _paster = new ClipboardPaster();
        _client = new TranscriptionClient();
        var dispatcher = new WpfDispatcher(Dispatcher);
        var discovery = new ServerDiscovery(new DnsSdBrowser());
        _server = new ServerHost(settings.Server, _client, new JobObjectLauncher(), discovery);
        _settingsService = new SettingsService(settings, _paths.SettingsFile, TimeSpan.FromMilliseconds(400), dispatcher);
        _settingsService.SaveFailed += error =>
            _overlay.ShowStatus(OverlayKind.Warning, "설정을 저장하지 못함 (이번 실행에만 적용)", error, TimeSpan.FromSeconds(6));
        var machine = new HotkeyStateMachine(hotkey, settings.HoldThresholdMs, KeyboardHook.IsPhysicallyDown);
        _controller = new DictationController(_settingsService, machine, hotkey, _server, discovery, _client, new AudioRecorder(), _paster,
            _overlay, _tray, Dispatcher);

        _tray.ExitRequested += () => Shutdown();
        var autostart = new Autostart(Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "voxt.exe"));
        _autostart = autostart;
        _tray.SettingsRequested += ShowSettings;
        _tray.SetStatus("서버 시작 중");

        _server.StatusChanged += status => Dispatcher.BeginInvoke(() =>
        {
            _controller.OnServerStatus(status);
            _settingsWindow?.RefreshModelLock();
        });
        _server.ExternalAddressChanged += url => Dispatcher.BeginInvoke(() => _controller.OnExternalAddressChanged(url));
        // 처음 실행에 이 PC에 모델이 없으면 받기 전에 묻는다: 원격 서버를 쓸 사람이 모르는 사이 수 GB를 받지 않게 (설계 §7.2).
        // 서버를 띄우지 않고 설정 창에서 "이 PC에 받기 / 다른 컴퓨터의 서버"를 고르게 한다
        if (firstRun && string.IsNullOrWhiteSpace(settings.Server.Url))
        {
            var model = Task.Run(() => ServerHost.QueryLocalModelAsync(settings.Server)).GetAwaiter().GetResult();
            if (model is { Ready: false })
            {
                Log.Info($"처음 실행: 이 PC에 모델 {model.Model}이 없어 받을지 묻습니다 ({model.DownloadBytes / 1e9:0.00}GB)");
                _settingsService.Set(["server", "runLocal"], false, s => s.Server.RunLocal = false);
            }
        }
        _server.Start();

        _machine = machine;
        _hook = StartHook(machine, out var hookError);
        // 실패하면 _hook이 null로 남고, 설정 창이 그 상태를 계속 보여 주며 다시 등록할 수 있게 한다
        if (hookError is not null) _overlay.ShowStatus(OverlayKind.Error, "단축키를 등록하지 못함", hookError, TimeSpan.FromSeconds(8));

        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;

        _showSettingsSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSettingsEventName);
        _showSettingsWait = ThreadPool.RegisterWaitForSingleObject(_showSettingsSignal,
            (_, _) => Dispatcher.BeginInvoke(ShowSettings), null, Timeout.Infinite, executeOnlyOnce: false);

        if (settingsError is not null)
            _overlay.ShowStatus(OverlayKind.Warning, "설정 파일 확인 필요", settingsError, TimeSpan.FromSeconds(8));

        // 새 버전 확인: 시작하고 조금 뒤, 그다음은 6시간마다. 저절로 바꾸지 않고 알리기만 한다
        _updater = new Updater(dispatcher, typeof(App).Assembly.GetName().Version);
        _updater.Changed += OnUpdateChanged;
        if (_updater.Phase != UpdatePhase.Unavailable)
        {
            _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            _updateTimer.Tick += async (_, _) =>
            {
                _updateTimer.Interval = TimeSpan.FromHours(6);
                await _updater.CheckAsync();
            };
            _updateTimer.Start();
        }
        // 방금 exe를 실행한 사람이 보는 창이라 포커스를 가져가도 된다. 모델 받는 진행이 맨 위 카드에 보인다
        if (firstRun) ShowSettings();
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend) Dispatcher.BeginInvoke(() => _controller?.OnSuspendOrLock());
        else if (e.Mode == PowerModes.Resume) OnResumeOrUnlock();
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        switch (e.Reason)
        {
            case SessionSwitchReason.SessionLock:
            case SessionSwitchReason.ConsoleDisconnect:
            case SessionSwitchReason.RemoteDisconnect:
                Dispatcher.BeginInvoke(() => _controller?.OnSuspendOrLock());
                break;
            case SessionSwitchReason.SessionUnlock:
            case SessionSwitchReason.ConsoleConnect:
            case SessionSwitchReason.RemoteConnect:
                OnResumeOrUnlock();
                break;
        }
    }

    /// <summary>키보드 훅을 건다. 실패하면 null을 돌려주고 <paramref name="error"/>에 이유를 담는다.</summary>
    private KeyboardHook? StartHook(HotkeyStateMachine machine, out string? error)
    {
        var hook = new KeyboardHook(machine, (action, reason) => Dispatcher.BeginInvoke(() => _controller?.OnHotkey(action, reason)));
        try
        {
            hook.Start();
            error = null;
            return hook;
        }
        catch (Exception ex)
        {
            Log.Error("키보드 훅 설치 실패", ex);
            hook.Dispose();
            error = ex.Message;
            return null;
        }
    }

    /// <summary>설정 창의 "다시 등록": 훅이 없으면 다시 건다. 성공하면 null, 실패하면 이유.</summary>
    private string? RetryHook()
    {
        if (_hook is not null || _machine is null) return null;
        _hook = StartHook(_machine, out var error);
        if (_hook is not null) Log.Info("키보드 훅 다시 설치함");
        return error;
    }

    /// <summary>절전 복귀·잠금 해제: 키 상태를 초기화하고, Windows가 훅을 떼었을 수 있으니 다시 건다.</summary>
    private void OnResumeOrUnlock()
    {
        _hook?.Reinstall();
        Dispatcher.BeginInvoke(() => _controller?.OnResumeOrUnlock());
    }

    /// <summary>설정 창은 하나만 연다. 이미 열려 있으면 앞으로 가져온다.</summary>
    private void ShowSettings()
    {
        if (_settingsWindow is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            open.PromptServerChoice();
            return;
        }
        if (_settingsService is null || _controller is null || _autostart is null || _tray is null) return;
        var autostart = _autostart;
        _settingsWindow = new SettingsWindow(_settingsService, _controller, () => _hook, RetryHook, autostart,
            enable => ToggleAutostart(autostart, enable), () => OpenWithShell(_paths.SettingsFile),
            () => _controller?.RestartServer(), () => OpenWithShell(Log.Directory), _tray.CreateWindowIcon(), _updater, ApplyUpdate,
            () => _ = _updater?.CheckAsync());
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void OnUpdateChanged()
    {
        _settingsWindow?.RefreshUpdate();
        // 새 버전마다 한 번만 알린다
        if (_updater is { Phase: UpdatePhase.Available, NewVersion: { } version } && version != _notifiedVersion)
        {
            _notifiedVersion = version;
            _tray?.ShowNotice($"voxt {version}이 나왔습니다", "눌러서 설정 창을 열고 '업데이트'를 누르면 받아서 다시 시작합니다.");
        }
    }

    /// <summary>설정 창의 "업데이트": 받아서, 끝나면 적용하고 다시 시작한다. 녹음·받아쓰는 중에는 하지 않는다.</summary>
    private async void ApplyUpdate()
    {
        if (_updater is null || _controller is null) return;
        if (_controller.ServerLockReason() is { } reason)
        {
            _controller.ShowInfo("지금은 업데이트하지 않음", reason);
            return;
        }
        if (_updater.Phase is UpdatePhase.Available or UpdatePhase.Failed) await _updater.DownloadAsync();
        if (_updater.Phase != UpdatePhase.Ready) return;
        if (_controller.ServerLockReason() is not null) return; // 받는 동안 녹음을 시작했다: 다시 누를 때 적용
        _updater.ApplyAfterExit();
        Shutdown(); // 정상 종료(설정 저장, 서버 정리) 뒤 Velopack이 바꾸고 다시 띄운다
    }

    private void ToggleAutostart(Autostart autostart, bool enable)
    {
        try
        {
            if (enable) autostart.Enable();
            else autostart.Disable();
            Log.Info(enable ? $"자동 실행 켬: {autostart.Command}" : "자동 실행 끔");
            _overlay?.ShowStatus(OverlayKind.Info, enable ? "Windows 시작 시 자동 실행 켬" : "자동 실행 끔",
                autoHide: TimeSpan.FromSeconds(1.5));
        }
        catch (Exception ex)
        {
            Log.Warn($"자동 실행 설정 실패: {ex.Message}");
            _overlay?.ShowStatus(OverlayKind.Error, "자동 실행을 바꾸지 못함", ex.Message, TimeSpan.FromSeconds(4));
        }
    }

    private static void OpenWithShell(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn($"열기 실패 {path}: {ex.Message}");
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _updateTimer?.Stop();
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        _showSettingsWait?.Unregister(null);
        _showSettingsSignal?.Dispose();
        _settingsWindow?.Close();
        _settingsService?.Flush();
        _hook?.Dispose();
        _controller?.Dispose();
        _settingsService?.Dispose();
        _server?.Dispose();
        _client?.Dispose();
        _paster?.Dispose();
        _tray?.Dispose();
        _overlay?.Close();
        if (_singleInstance is not null)
        {
            Log.Info("voxt 종료");
            _singleInstance.ReleaseMutex();
            _singleInstance.Dispose();
        }
        Log.Close();
        base.OnExit(e);
    }
}
