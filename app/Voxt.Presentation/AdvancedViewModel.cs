using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Voxt.Presentation;

public sealed partial class AdvancedViewModel(DictationService dictation, IShell shell, IAppPaths paths,
    SettingsService settings, Action? restartApp) : ObservableObject
{
    public string UiLanguage
    {
        get => settings.Current.UiLanguage;
        set
        {
            if (value == UiLanguage || value is not ("system" or "ko" or "en")) return;
            settings.Set(["uiLanguage"], value, s => s.UiLanguage = value);
            OnPropertyChanged();
            OnPropertyChanged(nameof(RestartHint));
            OnPropertyChanged(nameof(ShowRestart));
        }
    }

    private bool LanguageChanged => UiLanguage != settings.InitialUiLanguage;
    public Hint RestartHint => LanguageChanged ? new Hint(UiText.Current.RestartHint) : Hint.Empty;
    public bool ShowRestart => LanguageChanged && restartApp is not null;

    private bool _restarting;

    [RelayCommand]
    private void RestartApp()
    {
        if (_restarting || !ShowRestart) return;
        if (dictation.ServerLockReason() is { } reason)
        {
            dictation.ShowInfo(UiText.Current.RestartBlocked, reason);
            return;
        }
        _restarting = true;
        try { restartApp?.Invoke(); }
        catch (Exception ex)
        {
            _restarting = false;
            dictation.ShowInfo(UiText.Current.RestartBlocked, UiText.Current.RestartFailed(ex.Message));
        }
    }

    [RelayCommand]
    private void RestartServer()
    {
        // 녹음 중에 다시 시작하면 그 녹음을 받아쓸 서버가 없다. 받아쓰는 중(멈췄을 때)은 이 단추가 쓰일 곳이라 막지 않는다
        if (dictation.IsRecording) dictation.ShowInfo(UiText.Current.ServerRestartBlocked, UiText.Current.FinishRecording);
        else dictation.RestartServer();
    }

    [RelayCommand]
    private void OpenLogs() => shell.Open(Log.Directory);

    [RelayCommand]
    private void OpenSettingsFile() => shell.Open(paths.SettingsFile);
}
