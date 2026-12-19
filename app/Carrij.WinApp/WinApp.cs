using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Microsoft.Win32;
using Carrij.Audio;
using Carrij.Input;
using Carrij.Output;
using Carrij.Platform;
using Carrij.Presentation;
using Carrij.Ui;

namespace Carrij.WinApp;

/// <summary>Windows 앱의 조립 (Mac 앱의 MacApp에 해당).</summary>
public sealed class WinApp : Application
{
    private readonly WindowsAppPaths _paths = new();
    private readonly WasapiMicrophones _microphones = new();
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private EventWaitHandle? _showSettingsSignal;
    private RegisteredWaitHandle? _showSettingsWait;
    private CarrijApp? _vox;
    private ClipboardPaster? _paster;
    private OverlayWindow? _overlayWindow;
    private OverlayPresenter? _overlay;
    private NotifyAreaIcon? _tray;
    private SettingsWindow? _settingsWindow;
    private Autostart? _autostart;

    private static string IconPath => Path.Combine(AppContext.BaseDirectory, "carrij.ico");

    private StartupSettings _startup = null!;

    public override void Initialize()
    {
        _startup = StartupSettings.Load(_paths, () => System.Globalization.CultureInfo.CurrentUICulture.Name, isMac: false);
        UiTheme.Apply(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        _desktop = desktop;
        desktop.Exit += (_, _) => OnExit();

        Log.Info($"Carrij 시작 (Windows, v{typeof(WinApp).Assembly.GetName().Version})");
        Dispatcher.UIThread.UnhandledException += (_, args) =>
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

        var dispatcher = new AvaloniaDispatcher();
        _overlayWindow = new OverlayWindow(new WinOverlayPlatform());
        _overlay = new OverlayPresenter(_overlayWindow, dispatcher);
        _tray = new NotifyAreaIcon(IconPath, ShowSettings, () => desktop.Shutdown());
        _paster = new ClipboardPaster();
        var platform = new CarrijPlatform(_paths, dispatcher, _overlay, _tray,
            new AudioRecorder(), _microphones, _paster, new JobObjectLauncher(), new DnsSdBrowser(),
            (m, a) => new KeyboardHook(m, a), KeyboardHook.IsPhysicallyDown, typeof(WinApp).Assembly.GetName().Version,
            RestartApp: Environment.ProcessPath is null ? null : Restart, Firewall: new WindowsFirewall());
        _vox = new CarrijApp(platform, _startup);
        _autostart = new Autostart(Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "carrij.exe"));

        _vox.Start();
        RegisterSystemEvents();

        // 방금 실행 파일을 연 사람이 보는 창이라 포커스를 가져가도 된다. 모델 받는 진행이 맨 위에 보인다.
        // 설정 창에서 "지금 다시 시작"을 눌러 다시 띄운 것이면 그 창을 다시 연다 (macOS와 같게)
        if (_vox.IsFirstRun || desktop.Args is ["--wait-for-exit", ..]) ShowSettings();
    }

    private void Restart()
    {
        var start = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!,
            ["--wait-for-exit", Environment.ProcessId.ToString()]) { UseShellExecute = false };
        using var next = System.Diagnostics.Process.Start(start);
        if (next is not null) _desktop?.Shutdown();
    }

    private void RegisterSystemEvents()
    {
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;

        _showSettingsSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowSettingsEventName);
        _showSettingsWait = ThreadPool.RegisterWaitForSingleObject(_showSettingsSignal,
            (_, _) => Dispatcher.UIThread.Post(ShowSettings), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend) Dispatcher.UIThread.Post(() => _vox?.OnSuspendOrLock());
        else if (e.Mode == PowerModes.Resume) _vox?.OnResumeOrUnlock();
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        switch (e.Reason)
        {
            case SessionSwitchReason.SessionLock:
            case SessionSwitchReason.ConsoleDisconnect:
            case SessionSwitchReason.RemoteDisconnect:
                Dispatcher.UIThread.Post(() => _vox?.OnSuspendOrLock());
                break;
            case SessionSwitchReason.SessionUnlock:
            case SessionSwitchReason.ConsoleConnect:
            case SessionSwitchReason.RemoteConnect:
                _vox?.OnResumeOrUnlock();
                break;
        }
    }

    /// <summary>설정 창은 하나만 연다. 이미 열려 있으면 앞으로 가져오고, 아직 고르지 않았으면 다시 묻는다.</summary>
    private void ShowSettings()
    {
        if (_settingsWindow is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            open.PromptServerChoice();
            return;
        }
        if (_vox is null || _autostart is null || _paster is null) return;
        var viewModel = SettingsViewModel.Create(_vox, new SettingsPlatform(
            _autostart, new WindowsShell(), new WindowsClipboard(_paster), new WasapiRecorderFactory(), ApplyUpdate));
        _settingsWindow = new SettingsWindow(_vox.Settings, viewModel);
        if (File.Exists(IconPath)) _settingsWindow.Icon = new WindowIcon(IconPath);
        // 머리줄을 직접 그리는 창(테두리만)에는 시스템 메뉴가 없어 Alt+Space와 머리줄 오른쪽 누르기가 안 된다: 시스템 메뉴만 더한다
        Win32Properties.AddWindowStylesCallback(_settingsWindow, (style, exStyle) => (style | NativeMethods.WS_SYSMENU, exStyle));
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private async void ApplyUpdate()
    {
        if (_vox is not null && await _vox.PrepareUpdateAsync())
            _desktop?.Shutdown(); // 정상 종료(설정 저장, 서버 정리) 뒤 Velopack이 바꾸고 다시 띄운다
    }

    private void OnExit()
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        _showSettingsWait?.Unregister(null);
        _showSettingsSignal?.Dispose();
        _settingsWindow?.Close();
        _vox?.Dispose();
        _paster?.Dispose();
        _tray?.Dispose();
        _overlay?.Dispose();
        _overlayWindow?.Close();
    }
}
