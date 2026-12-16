namespace Voxt.Presentation;

public sealed class SettingsViewModel : IDisposable
{
    private readonly SettingsService _settings;
    private readonly IUiDispatcher _dispatcher;

    public HotkeyViewModel Hotkey { get; }
    public MicrophoneViewModel Microphone { get; }
    public TranscriptionViewModel Transcription { get; }
    public InstalledModelsViewModel InstalledModels { get; }
    public UpdateViewModel Update { get; }
    public BehaviorViewModel Behavior { get; }
    public AdvancedViewModel Advanced { get; }

    public SettingsViewModel(SettingsService settings, DictationService dictation, Updater? updater,
        IAutostart autostart, IShell shell, IAppPaths paths, IOverlay overlay, IUiDispatcher dispatcher,
        Func<IHotkeySource?> hook, Func<string?> retryHook,
        IMicrophones microphones, IAudioRecorderFactory recorderFactory,
        Action applyUpdate, Action checkUpdate, string fallbackVersion)
    {
        _settings = settings;
        _dispatcher = dispatcher;
        Hotkey = new(dictation, hook, retryHook, dispatcher);
        Microphone = new(settings, dictation, microphones, recorderFactory, dispatcher, TimeProvider.System);
        Transcription = new(settings, dictation, dispatcher);
        InstalledModels = new(settings, dictation);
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
        Transcription.Refresh();
        Behavior.RefreshAutostart();
    }

    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        Microphone.Dispose();
        Hotkey.Dispose();
    }
}
