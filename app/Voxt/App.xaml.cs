using System.Diagnostics;
using System.Windows;
using Microsoft.Win32;
using Voxt.Audio;
using Voxt.Input;
using Voxt.Output;
using Voxt.Platform;
using Voxt.UI;

namespace Voxt;

public partial class App : Application
{
    private const string ShowSettingsEventName = @"Local\voxt-show-settings";

    private readonly IAppPaths _paths = new WindowsAppPaths();
    private Mutex? _singleInstance;
    private EventWaitHandle? _showSettingsSignal;
    private RegisteredWaitHandle? _showSettingsWait;
    private VoxtApp? _vox;
    private ClipboardPaster? _paster;
    private OverlayWindow? _overlay;
    private TrayIcon? _tray;
    private SettingsWindow? _settingsWindow;
    private Autostart? _autostart;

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

        _overlay = new OverlayWindow();
        _tray = new TrayIcon();
        _paster = new ClipboardPaster();
        var platform = new VoxtPlatform(_paths, new WpfDispatcher(Dispatcher), _overlay, _tray,
            new AudioRecorder(), new WasapiMicrophones(), _paster, new JobObjectLauncher(), new DnsSdBrowser(),
            (m, a) => new KeyboardHook(m, a), KeyboardHook.IsPhysicallyDown, typeof(App).Assembly.GetName().Version);
        _vox = new VoxtApp(platform);
        _vox.ServerStatusChanged += () => _settingsWindow?.RefreshModelLock();
        _vox.Updater.Changed += () => _settingsWindow?.RefreshUpdate();
        _tray.ExitRequested += () => Shutdown();
        _tray.SettingsRequested += ShowSettings;
        _autostart = new Autostart(Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "voxt.exe"));

        _vox.Start();
        RegisterSystemEvents();

        // 방금 exe를 실행한 사람이 보는 창이라 포커스를 가져가도 된다. 모델 받는 진행이 맨 위 카드에 보인다
        if (_vox.IsFirstRun) ShowSettings();
    }

    private void RegisterSystemEvents()
    {
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;

        _showSettingsSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSettingsEventName);
        _showSettingsWait = ThreadPool.RegisterWaitForSingleObject(_showSettingsSignal,
            (_, _) => Dispatcher.BeginInvoke(ShowSettings), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend) Dispatcher.BeginInvoke(() => _vox?.OnSuspendOrLock());
        else if (e.Mode == PowerModes.Resume) _vox?.OnResumeOrUnlock();
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        switch (e.Reason)
        {
            case SessionSwitchReason.SessionLock:
            case SessionSwitchReason.ConsoleDisconnect:
            case SessionSwitchReason.RemoteDisconnect:
                Dispatcher.BeginInvoke(() => _vox?.OnSuspendOrLock());
                break;
            case SessionSwitchReason.SessionUnlock:
            case SessionSwitchReason.ConsoleConnect:
            case SessionSwitchReason.RemoteConnect:
                _vox?.OnResumeOrUnlock();
                break;
        }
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
        if (_vox is null || _autostart is null || _tray is null) return;
        var autostart = _autostart;
        _settingsWindow = new SettingsWindow(_vox.Settings, _vox.Dictation, () => _vox.Hook, _vox.RetryHook, autostart,
            enable => ToggleAutostart(autostart, enable), () => OpenWithShell(_paths.SettingsFile),
            () => _vox.Dictation.RestartServer(), () => OpenWithShell(Log.Directory), _tray.CreateWindowIcon(), _vox.Updater, ApplyUpdate,
            () => _ = _vox.Updater.CheckAsync());
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private async void ApplyUpdate()
    {
        if (_vox is not null && await _vox.PrepareUpdateAsync())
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
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        _showSettingsWait?.Unregister(null);
        _showSettingsSignal?.Dispose();
        _settingsWindow?.Close();
        _vox?.Dispose();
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
