using CommunityToolkit.Mvvm.ComponentModel;

namespace Carrij.Presentation;

public sealed partial class BehaviorViewModel(SettingsService settings, DictationService dictation,
    IAutostart autostart, IOverlay overlay, IUiDispatcher dispatcher) : ObservableObject
{
    public string AutostartHeader => UiText.Current.AutostartHeader;

    private AppSettings Settings => settings.Current;

    [ObservableProperty] private bool _autoPaste;
    [ObservableProperty] private bool _restoreClipboard;
    [ObservableProperty] private string _autostartDescription = "";

    private bool _autostart;
    public bool Autostart
    {
        get => _autostart;
        set
        {
            if (!SetProperty(ref _autostart, value)) return;
            ToggleAutostart(value);
            dispatcher.Post(RefreshAutostart);
        }
    }

    private void ToggleAutostart(bool enable)
    {
        try
        {
            if (enable) autostart.Enable();
            else autostart.Disable();
            Log.Info(enable ? $"자동 실행 켬: {autostart.Command}" : "자동 실행 끔");
            overlay.ShowStatus(OverlayKind.Info, enable ? UiText.Current.AutostartEnabled : UiText.Current.AutostartOff,
                autoHide: TimeSpan.FromSeconds(1.5));
        }
        catch (Exception ex)
        {
            Log.Warn($"자동 실행 설정 실패: {ex.Message}");
            overlay.ShowStatus(OverlayKind.Error, UiText.Current.AutostartFailed, ex.Message, TimeSpan.FromSeconds(4));
        }
    }

    public void RefreshAutostart()
    {
        AutostartState state;
        try
        {
            state = autostart.GetState();
        }
        catch (Exception ex)
        {
            AutostartDescription = UiText.Current.AutostartRead(ex.Message);
            return;
        }
        SetProperty(ref _autostart, state == AutostartState.On, nameof(Autostart));
        AutostartDescription = state switch
        {
            AutostartState.OtherPath => UiText.Current.OtherPath,
            AutostartState.DisabledInTaskManager => UiText.Current.DisabledStartup,
            _ => UiText.Current.AutostartDescription,
        };
    }

    partial void OnAutoPasteChanged(bool value)
    {
        if (value != Settings.Paste.AutoPaste)
            settings.Set(["paste", "autoPaste"], value, s => s.Paste.AutoPaste = value);
    }

    partial void OnRestoreClipboardChanged(bool value)
    {
        if (value != Settings.Paste.RestoreClipboard)
            settings.Set(["paste", "restoreClipboard"], value, s => s.Paste.RestoreClipboard = value);
    }

    // Stepper의 범위는 표시와 조작에만 쓴다. 설정 파일의 범위 밖 값과 분 미만의 초는 그대로 둔다.
    public const double HoldMin = 150, HoldMax = 800;
    public const double MaxMinutesMin = 1, MaxMinutesMax = 8;
    public const double MinSecondsMin = 0.2, MinSecondsMax = 2;
    public const double ShortMin = 0, ShortMax = 10;
    public const double DelayMin = 200, DelayMax = 3000;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HoldThresholdMsText))]
    private double _holdThresholdMs;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(MaxRecordingMinutesText))]
    private double _maxRecordingMinutes;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(MinRecordingSecondsText))]
    private double _minRecordingSeconds;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShortClipSecondsText))]
    private double _shortClipSeconds;
    [ObservableProperty] private string _shortClipLanguage = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(RestoreDelayMsText))]
    private double _restoreDelayMs;

    public string HoldThresholdMsText => $"{Math.Clamp(HoldThresholdMs, HoldMin, HoldMax):0}ms";
    public string MaxRecordingMinutesText => UiText.Current.Minutes(Math.Clamp(MaxRecordingMinutes, MaxMinutesMin, MaxMinutesMax));
    public string MinRecordingSecondsText => UiText.Current.Seconds(Math.Clamp(MinRecordingSeconds, MinSecondsMin, MinSecondsMax));
    public string ShortClipSecondsText => ShortClipSeconds <= ShortMin ? UiText.Current.Off : UiText.Current.ShortSeconds(Math.Clamp(ShortClipSeconds, ShortMin, ShortMax));
    public string RestoreDelayMsText => $"{Math.Clamp(RestoreDelayMs, DelayMin, DelayMax):0}ms";

    // RangeBase가 범위 끝값을 돌려주더라도 원래 설정을 덮어쓰지 않는다.
    private static bool IsCurrent(double value, double current, double min, double max) =>
        value == current || value == Math.Clamp(current, min, max);

    partial void OnHoldThresholdMsChanged(double value)
    {
        if (!IsCurrent(value, Settings.HoldThresholdMs, HoldMin, HoldMax)) dictation.SetHoldThreshold((int)value);
    }

    partial void OnMaxRecordingMinutesChanged(double value)
    {
        if (IsCurrent(value, Math.Round(Settings.MaxRecordingSeconds / 60), MaxMinutesMin, MaxMinutesMax)) return;
        int seconds = (int)value * 60;
        settings.Set(["maxRecordingSeconds"], seconds, s => s.MaxRecordingSeconds = seconds);
    }

    partial void OnMinRecordingSecondsChanged(double value)
    {
        if (!IsCurrent(value, Settings.MinRecordingSeconds, MinSecondsMin, MinSecondsMax))
            settings.Set(["minRecordingSeconds"], value, s => s.MinRecordingSeconds = value);
    }

    partial void OnShortClipSecondsChanged(double value)
    {
        if (!IsCurrent(value, Settings.ShortClipSeconds, ShortMin, ShortMax))
            settings.Set(["shortClipSeconds"], value, s => s.ShortClipSeconds = value);
    }

    partial void OnShortClipLanguageChanged(string value)
    {
        if (!string.Equals(value, Settings.ShortClipLanguage, StringComparison.OrdinalIgnoreCase))
            settings.Set(["shortClipLanguage"], value, s => s.ShortClipLanguage = value);
    }

    partial void OnRestoreDelayMsChanged(double value)
    {
        if (IsCurrent(value, Settings.Paste.RestoreDelayMs, DelayMin, DelayMax)) return;
        int ms = (int)value;
        settings.Set(["paste", "restoreDelayMs"], ms, s => s.Paste.RestoreDelayMs = ms);
    }

    [ObservableProperty] private bool _restoreEnabled;
    [ObservableProperty] private string _restoreDescription = "";
    [ObservableProperty] private bool _restoreDelayEnabled;
    [ObservableProperty] private string _restoreDelayDescription = "";
    [ObservableProperty] private bool _shortEnabled;
    [ObservableProperty] private string _shortDescription = "";
    [ObservableProperty] private bool _shortLanguageEnabled;
    [ObservableProperty] private string _shortLanguageDescription = "";

    public void Refresh()
    {
        RefreshValues();
        RefreshAutostart();
    }

    internal void RefreshValues()
    {
        AutoPaste = Settings.Paste.AutoPaste;
        RestoreClipboard = Settings.Paste.RestoreClipboard;
        HoldThresholdMs = Settings.HoldThresholdMs;
        MaxRecordingMinutes = Math.Round(Settings.MaxRecordingSeconds / 60);
        MinRecordingSeconds = Settings.MinRecordingSeconds;
        ShortClipSeconds = Settings.ShortClipSeconds;
        ShortClipLanguage = Settings.ShortClipLanguage;
        RestoreDelayMs = Settings.Paste.RestoreDelayMs;

        var paste = Settings.Paste;
        RestoreEnabled = paste.AutoPaste;
        RestoreDescription = paste.AutoPaste ? UiText.Current.RestoreHelp
            : paste.RestoreClipboard ? UiText.Current.RestorePaused : UiText.Current.NeedsPaste;
        RestoreDelayEnabled = paste.AutoPaste && paste.RestoreClipboard;
        RestoreDelayDescription = !paste.AutoPaste ? UiText.Current.PasteRequired : !paste.RestoreClipboard ? UiText.Current.RestoreRequired
            : UiText.Current.IncreaseDelay;

        ShortEnabled = string.Equals(Settings.Language, "auto", StringComparison.OrdinalIgnoreCase);
        ShortDescription = ShortEnabled ? UiText.Current.ShortHelp : UiText.Current.AutoOnly;
        ShortLanguageDescription = !ShortEnabled ? UiText.Current.AutoOnly
            : Settings.ShortClipSeconds <= 0 ? UiText.Current.ShortDisabled
            : Settings.ShortClipSeconds <= Settings.MinRecordingSeconds ? UiText.Current.ShortBelowMin
            : "";
        ShortLanguageEnabled = ShortEnabled && Settings.ShortClipSeconds > 0 && Settings.ShortClipSeconds > Settings.MinRecordingSeconds;
    }
}
