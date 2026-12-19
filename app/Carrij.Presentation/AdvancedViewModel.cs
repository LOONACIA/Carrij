using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Carrij.Presentation;

public sealed partial class AdvancedViewModel(DictationService dictation, IShell shell, IAppPaths paths,
    SettingsService settings, IUiDispatcher dispatcher, Action? restartApp) : ObservableObject
{
    /// <summary>이 PC의 서버가 인코더를 돌릴 곳: auto 또는 cpu (settings.json의 server.device. webgpu는 파일에서만).</summary>
    public string Device
    {
        get => settings.Current.Server.Device;
        set
        {
            if (string.Equals(value, Device, StringComparison.OrdinalIgnoreCase) || value is not ("auto" or "cpu")) return;
            if (!DeviceEnabled)
            {
                dispatcher.Post(RefreshDevice); // 원래 값으로 되돌린다
                return;
            }
            dictation.SwitchDevice(value);
            RefreshDevice();
        }
    }

    /// <summary>원격 서버를 쓰는 동안(그 서버가 정함)이나 녹음·변환 중에는 바꿀 수 없다.</summary>
    public bool DeviceEnabled => !dictation.IsRemote && dictation.ModelLockReason() is null;

    public string DeviceDescription => dictation.IsRemote ? UiText.Current.DeviceRemoteHelp
        : dictation.ModelLockReason() is { } reason ? reason
        : Device.ToLowerInvariant() switch
        {
            "auto" => UiText.Current.DeviceAutoHelp,
            "cpu" => UiText.Current.DeviceCpuHelp,
            _ => UiText.Current.FromSettings(Device),
        };

    /// <summary>서버 상태·설정이 바뀌면 (설정 창이 부른다).</summary>
    public void RefreshDevice()
    {
        OnPropertyChanged(nameof(Device));
        OnPropertyChanged(nameof(DeviceEnabled));
        OnPropertyChanged(nameof(DeviceDescription));
    }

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
