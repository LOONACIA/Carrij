using CommunityToolkit.Mvvm.Input;

namespace Voxt.Presentation;

public sealed partial class AdvancedViewModel(DictationService dictation, IShell shell, IAppPaths paths)
{
    [RelayCommand]
    private void RestartServer()
    {
        // 녹음 중에 다시 시작하면 그 녹음을 받아쓸 서버가 없다. 받아쓰는 중(멈췄을 때)은 이 단추가 쓰일 곳이라 막지 않는다
        if (dictation.IsRecording) dictation.ShowInfo("서버를 다시 시작하지 않음", "녹음을 마친 뒤 눌러 주세요");
        else dictation.RestartServer();
    }

    [RelayCommand]
    private void OpenLogs() => shell.Open(Log.Directory);

    [RelayCommand]
    private void OpenSettingsFile() => shell.Open(paths.SettingsFile);
}
