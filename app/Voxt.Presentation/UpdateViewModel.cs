using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Voxt.Presentation;

public sealed partial class UpdateViewModel(Updater? updater, Action applyUpdate, Action checkUpdate,
    string fallbackVersion) : ObservableObject
{
    [ObservableProperty] private bool _noticeVisible;
    [ObservableProperty] private string _noticeText = "";
    [ObservableProperty] private string _buttonText = "";
    [ObservableProperty] private bool _buttonEnabled;
    [ObservableProperty] private string _versionDescription = "";
    [ObservableProperty] private string _versionButtonText = "";
    [ObservableProperty] private bool _versionButtonEnabled;

    [RelayCommand]
    private void ApplyUpdate() => applyUpdate();

    [RelayCommand]
    private void Version()
    {
        if (updater?.Phase is UpdatePhase.Available or UpdatePhase.Ready) applyUpdate();
        else checkUpdate();
    }

    public void Refresh()
    {
        var u = updater;
        var phase = u?.Phase ?? UpdatePhase.Unavailable;
        string current = u?.CurrentVersion ?? fallbackVersion;

        // 맨 위 카드: 새 버전이 있을 때만
        bool notice = phase is UpdatePhase.Available or UpdatePhase.Downloading or UpdatePhase.Ready || phase == UpdatePhase.Failed && u?.NewVersion is not null;
        NoticeVisible = notice;
        NoticeText = phase switch
        {
            UpdatePhase.Downloading => $"새 버전 {u!.NewVersion}을 받는 중 ({u.Percent}%)",
            UpdatePhase.Ready => $"새 버전 {u!.NewVersion}을 받았습니다 · 누르면 다시 시작합니다",
            UpdatePhase.Failed => $"{u!.Error} · 다시 눌러 보세요",
            _ => $"새 버전 {u?.NewVersion}이 나왔습니다 (지금 {current})",
        };
        ButtonText = phase == UpdatePhase.Ready ? "다시 시작" : "업데이트";
        ButtonEnabled = phase != UpdatePhase.Downloading;

        // 고급의 버전 줄
        VersionDescription = phase switch
        {
            UpdatePhase.Unavailable => $"voxt {current} · 설치 파일로 설치하지 않아 업데이트를 확인하지 않습니다",
            UpdatePhase.Checking => $"voxt {current} · 확인하는 중",
            UpdatePhase.UpToDate => $"voxt {current} · 최신 버전입니다",
            UpdatePhase.Available => $"voxt {current} · 새 버전 {u!.NewVersion}",
            UpdatePhase.Downloading => $"voxt {current} · {u!.NewVersion} 받는 중 ({u.Percent}%)",
            UpdatePhase.Ready => $"voxt {current} · {u!.NewVersion}을 받아 둠",
            UpdatePhase.Failed => $"voxt {current} · {u!.Error}",
            _ => $"voxt {current}",
        };
        VersionButtonText = phase switch
        {
            UpdatePhase.Available or UpdatePhase.Downloading => "업데이트",
            UpdatePhase.Ready => "다시 시작",
            _ => "업데이트 확인",
        };
        VersionButtonEnabled = phase is not (UpdatePhase.Unavailable or UpdatePhase.Checking or UpdatePhase.Downloading);
    }
}
