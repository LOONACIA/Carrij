namespace Voxt.Presentation;

public sealed class SettingsViewModel : IDisposable
{
    private readonly SettingsService _settings;
    private readonly IUiDispatcher _dispatcher;

    public HotkeyViewModel Hotkey { get; }
    public MicrophoneViewModel Microphone { get; }
    public ServerViewModel Server { get; }
    public TranscriptionViewModel Transcription { get; }
    public InstalledModelsViewModel InstalledModels { get; }
    public UpdateViewModel Update { get; }
    public BehaviorViewModel Behavior { get; }
    public AdvancedViewModel Advanced { get; }

    public SettingsViewModel(SettingsService settings, DictationService dictation, Updater? updater,
        IAutostart autostart, IShell shell, IAppPaths paths, IOverlay overlay, IUiDispatcher dispatcher,
        Func<IHotkeySource?> hook, Func<string?> retryHook,
        IMicrophones microphones, IAudioRecorderFactory recorderFactory,
        Action applyUpdate, Action checkUpdate, string fallbackVersion, IClipboard clipboard,
        Func<ServerSettings, string?, Task<Server.LocalModelStatus?>>? query = null, TimeProvider? time = null)
    {
        _settings = settings;
        _dispatcher = dispatcher;
        Hotkey = new(dictation, hook, retryHook, dispatcher);
        Microphone = new(settings, dictation, microphones, recorderFactory, dispatcher, TimeProvider.System);
        Server = new(settings, dictation, RefreshModelLock, dispatcher, clipboard, time ?? TimeProvider.System, query);
        Transcription = new(settings, dictation, dispatcher, Server, RefreshModelLock);
        InstalledModels = new(settings, dictation);
        InstalledModels.Deleted += OnModelDeleted;
        Update = new(updater, applyUpdate, checkUpdate, fallbackVersion);
        Behavior = new(settings, dictation, autostart, overlay, dispatcher);
        Advanced = new(dictation, shell, paths);
        Update.Refresh();
        settings.Changed += OnSettingsChanged;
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
        Server.Refresh();
    }

    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        InstalledModels.Deleted -= OnModelDeleted;
        Server.Dispose();
        Microphone.Dispose();
        Hotkey.Dispose();
    }
}
