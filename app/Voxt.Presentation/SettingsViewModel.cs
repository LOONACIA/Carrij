namespace Voxt.Presentation;

public sealed class SettingsViewModel : IDisposable
{
    private readonly SettingsService _settings;
    private readonly IUiDispatcher _dispatcher;

    public UpdateViewModel Update { get; }
    public BehaviorViewModel Behavior { get; }
    public AdvancedViewModel Advanced { get; }

    public SettingsViewModel(SettingsService settings, DictationService dictation, Updater? updater,
        IAutostart autostart, IShell shell, IAppPaths paths, IOverlay overlay, IUiDispatcher dispatcher,
        Action applyUpdate, Action checkUpdate, string fallbackVersion)
    {
        _settings = settings;
        _dispatcher = dispatcher;
        Update = new(updater, applyUpdate, checkUpdate, fallbackVersion);
        Behavior = new(settings, dictation, autostart, overlay, dispatcher);
        Advanced = new(dictation, shell, paths);
        Update.Refresh();
        settings.Changed += OnSettingsChanged;
    }

    // 아직 창에서 채우는 단축키·받아쓰기와 마이크를 같은 Post 안에서 갱신한다.
    public event Action? Refreshing;
    public event Action? ValuesRefreshed;
    public event Action? SettingsChanged;

    private void OnSettingsChanged() => _dispatcher.Post(() =>
    {
        Refresh();
        SettingsChanged?.Invoke();
    });

    public void Refresh()
    {
        Refreshing?.Invoke();
        Behavior.RefreshValues();
        ValuesRefreshed?.Invoke();
        Behavior.RefreshAutostart();
    }

    public void Dispose() => _settings.Changed -= OnSettingsChanged;
}
