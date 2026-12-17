using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Voxt.Mac;
using Voxt.Presentation;
using Voxt.Ui;

namespace Voxt.MacApp;

/// <summary>macOS 앱의 조립 (Windows의 App.xaml.cs에 해당).</summary>
public sealed class MacApp : Application
{
    private readonly MacAppPaths _paths = new();
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private VoxtApp? _vox;
    private OverlayWindow? _overlayWindow;
    private OverlayPresenter? _overlay;
    private MenuBar? _menuBar;
    private SettingsWindow? _settingsWindow;
    private MacAutostart? _autostart;

    public override void Initialize() => UiTheme.Apply(this);

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        _desktop = desktop;
        desktop.Exit += (_, _) => OnExit();

        Log.Info($"voxt 시작 (macOS, v{typeof(MacApp).Assembly.GetName().Version})");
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
        _overlayWindow = new OverlayWindow(new MacOverlayPlatform());
        _overlay = new OverlayPresenter(_overlayWindow, dispatcher);
        _menuBar = new MenuBar(this, ShowSettings, () => desktop.Shutdown());
        var platform = new VoxtPlatform(_paths, dispatcher, _overlay, _menuBar,
            new MacAudioRecorder(), new MacMicrophones(), new MacPaster(), new MacProcessLauncher(), new MacDnsSdBrowser(),
            (m, a) => new MacKeyboardHook(m, a), MacKeyboardHook.IsPhysicallyDown, typeof(MacApp).Assembly.GetName().Version,
            Conventions: PlatformConventions.MacOS, MissingHotkeyPermissions: MacPermissions.Missing);
        _vox = new VoxtApp(platform);
        _autostart = new MacAutostart(Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "voxt"));

        _vox.Start();
        // 마이크·알림 권한은 시작할 때 묻는다 (아직 정하지 않았을 때 한 번만). 첫 단축키에서 묻으면 그 녹음이 권한 묻기로 끝난다.
        // 키보드 권한(단축키·붙여넣기)은 훅을 켤 때 묻는다 (MacPermissions)
        _ = MacMicrophonePermission.RequestAsync();
        MacNotifications.RequestAuthorization();
        MacSystemEvents.Start(suspending => Dispatcher.UIThread.Post(() =>
        {
            if (suspending) _vox?.OnSuspendOrLock();
            else _vox?.OnResumeOrUnlock();
        }));
        // 번들을 다시 열면(Finder·Spotlight·Dock) 설정 창
        if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
            activatable.Activated += (_, e) =>
            {
                if (e.Kind == ActivationKind.Reopen) ShowSettings();
            };

        // 방금 앱을 연 사람이 보는 창이라 앞으로 가져와도 된다
        // 단축키 권한이 없으면 설정 창의 단축키 칸이 무엇을 허용할지 안내한다 (macOS 27.3은 허용 창을 띄우지 않고 목록에만 올린다)
        if (_vox.IsFirstRun || _vox.HookPermission is not null) ShowSettings();
    }

    /// <summary>설정 창은 하나만 연다. 이미 열려 있으면 앞으로 가져온다.</summary>
    private void ShowSettings()
    {
        MacWindows.ActivateApp();
        if (_settingsWindow is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        if (_vox is null || _autostart is null) return;
        var viewModel = SettingsViewModel.Create(_vox, new SettingsPlatform(
            _autostart, new MacShell(), new MacClipboard(), new MacAudioRecorderFactory(), ApplyUpdate));
        _settingsWindow = new SettingsWindow(_vox.Settings, viewModel);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private async void ApplyUpdate()
    {
        if (_vox is not null && await _vox.PrepareUpdateAsync())
            _desktop?.Shutdown();
    }

    private void OnExit()
    {
        MacSystemEvents.Stop();
        _settingsWindow?.Close();
        _vox?.Dispose();
        _menuBar?.Dispose();
        _overlay?.Dispose();
        _overlayWindow?.Close();
        Log.Info("voxt 종료");
        Log.Close();
    }
}
