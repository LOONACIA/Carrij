using Carrij.Input;
namespace Carrij.Presentation;

public enum EscapeAction { Ignore, Handled, Close }

public sealed record SettingsPlatform(
    IAutostart Autostart, IShell Shell, IClipboard Clipboard, IAudioRecorderFactory RecorderFactory, Action ApplyUpdate);

public sealed class SettingsViewModel : IDisposable
{
    private readonly DictationService _dictation;
    private readonly Updater? _updater;
    private readonly SettingsService _settings;
    private readonly IUiDispatcher _dispatcher;

    public HotkeyViewModel Hotkey { get; }
    public MicrophoneViewModel Microphone { get; }
    public ServerViewModel Server { get; }
    public TranscriptionViewModel Transcription { get; }
    public InstalledModelsViewModel InstalledModels { get; }
    public UpdateViewModel Update { get; }
    public ServerUpdateViewModel ServerUpdate { get; }
    public ShareViewModel Share { get; }
    public BehaviorViewModel Behavior { get; }
    public AdvancedViewModel Advanced { get; }

    public static SettingsViewModel Create(CarrijApp app, SettingsPlatform platform) =>
        new(app.Settings, app.Dictation, app.Updater, platform.Autostart,
            platform.Shell, app.Platform.Paths, app.Platform.Overlay, app.Platform.Dispatcher,
            () => app.Hook, app.RetryHook, app.Platform.Microphones, platform.RecorderFactory, platform.ApplyUpdate,
            () => _ = app.Updater.CheckAsync(), app.Platform.AppVersion?.ToString(3) ?? "?", platform.Clipboard,
            conventions: app.Platform.Conventions, missingPermissions: app.MissingHotkeyPermissions, restartApp: app.Platform.RestartApp);

    public SettingsViewModel(SettingsService settings, DictationService dictation, Updater? updater,
        IAutostart autostart, IShell shell, IAppPaths paths, IOverlay overlay, IUiDispatcher dispatcher,
        Func<IHotkeySource?> hook, Func<string?> retryHook,
        IMicrophones microphones, IAudioRecorderFactory recorderFactory,
        Action applyUpdate, Action checkUpdate, string fallbackVersion, IClipboard clipboard,
        Func<ServerSettings, string?, Task<Client.LocalModelStatus?>>? query = null, TimeProvider? time = null,
        PlatformConventions? conventions = null, Func<IReadOnlyList<HotkeyPermission>>? missingPermissions = null,
        Action? restartApp = null, Func<string, Task<IReadOnlyList<string>>>? releaseNotes = null)
    {
        _dictation = dictation;
        _updater = updater;
        _settings = settings;
        _dispatcher = dispatcher;
        Hotkey = new(dictation, hook, retryHook, dispatcher, conventions: conventions, missingPermissions: missingPermissions, shell: shell);
        Microphone = new(settings, dictation, microphones, recorderFactory, dispatcher, TimeProvider.System);
        Server = new(settings, dictation, RefreshModelLock, dispatcher, clipboard, time ?? TimeProvider.System, query);
        Transcription = new(settings, dictation, dispatcher, Server, RefreshModelLock);
        InstalledModels = new(settings, dictation);
        InstalledModels.Deleted += OnModelDeleted;
        Update = new(updater, applyUpdate, checkUpdate, fallbackVersion, shell, () => dictation.RemoteServerVersion);
        Share = new(settings, dictation, dispatcher, time ?? TimeProvider.System, () => Server.WantRemote);
        ServerUpdate = new(dictation, clipboard, dispatcher, time ?? TimeProvider.System, updater?.CurrentVersion ?? fallbackVersion,
            updater, shell, releaseNotes);
        Behavior = new(settings, dictation, autostart, overlay, dispatcher);
        Advanced = new(dictation, shell, paths, settings, dispatcher, restartApp);
        Update.Refresh();
        settings.Changed += OnSettingsChanged;
        dictation.ServerStatusChanged += RefreshModelLock;
        if (updater is not null)
        {
            updater.Changed += Update.Refresh;
            updater.Changed += ServerUpdate.Refresh;
            // 창을 열었을 때 확인이 오래됐으면 다시: 맨 위 카드가 지금 상태를 보이게
            _ = updater.CheckIfStaleAsync(TimeSpan.FromHours(1));
        }
    }

    public void OnWindowActivated()
    {
        Hotkey.OnWindowActivated();
        RefreshModelLock();
        Behavior.RefreshAutostart();
    }

    public void OnWindowDeactivated() => Hotkey.OnWindowDeactivated();

    public EscapeAction HandleEscape()
    {
        if (Hotkey.IsCapturing) return EscapeAction.Ignore;
        return Server.HandleEscape() ? EscapeAction.Handled : EscapeAction.Close;
    }

    private void OnSettingsChanged() => _dispatcher.Post(() =>
    {
        Refresh();
        Microphone.Refresh();
    });

    public void Refresh()
    {
        Hotkey.Refresh();
        Transcription.RefreshLanguageAndMode();
        Behavior.RefreshValues();
        RefreshModelLock();
        Behavior.RefreshAutostart();
    }

    private void OnModelDeleted() => Server.LocalModelKey = null; // 받을 크기가 바뀌었다

    public void RefreshModelLock()
    {
        Transcription.Refresh();
        Advanced?.RefreshDevice(); // 생성 중에 불릴 수 있다
        Server.Refresh();
        Share.Refresh();
        ServerUpdate?.Refresh();
        Update?.Refresh(); // 서버 버전이 바뀌면 "서버도 업데이트" 줄
    }

    public void Dispose()
    {
        if (_updater is not null)
        {
            _updater.Changed -= Update.Refresh;
            _updater.Changed -= ServerUpdate.Refresh;
        }
        _dictation.ServerStatusChanged -= RefreshModelLock;
        _settings.Changed -= OnSettingsChanged;
        InstalledModels.Deleted -= OnModelDeleted;
        Server.Dispose();
        Share.Dispose();
        Microphone.Dispose();
        Hotkey.Dispose();
    }
}
