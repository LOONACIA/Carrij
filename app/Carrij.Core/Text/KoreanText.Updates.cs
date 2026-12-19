namespace Carrij;

public sealed partial class KoreanText
{
    public override string UpdatingServer => "서버를 업데이트하는 중 · 끝나면 다시 연결합니다";
    public override string CommandRequired => "앱에서 업데이트할 수 없는 서버입니다 · 명령을 복사해 Mac 터미널에서 실행하세요";
    public override string UpdateCopied => "명령을 복사했습니다 · Mac 터미널에 붙여 넣으면 서버를 업데이트합니다";
    public override string Notified => "서버 PC에 알렸습니다 · 그 PC에서 Carrij를 업데이트하면 서버도 함께 바뀝니다";
    public override string RetryError(string? error) => $"{error} · 다시 눌러 보세요";
    public override string ServerUpdateAvailable(string? version, string? current) => $"서버 새 버전 {version} 사용 가능 (지금 {current})";
    public override string ServerAlsoOld(string? current) => $"서버(지금 {current})도 업데이트가 필요합니다 · Carrij를 업데이트하면 이 자리에서 이어서 할 수 있습니다";
    public override string ServerUpdateNotice(string? version) => $"Carrij 서버 새 버전 {version} 사용 가능";
    public override string ServerUpdateNoticeText => "눌러서 설정 창을 열면 서버를 업데이트할 수 있습니다.";
    public override string CopyCommand => "명령 복사";
    public override string NotifyServer => "서버 PC에 알리기";
    public override string UpdateServer => "서버 업데이트";
    public override string CopyFailed => "클립보드에 복사하지 못했습니다";
    public override string ServerCurrent => "서버가 최신입니다";
    public override string NoNewServer => "더 새 서버 릴리스가 없습니다";
    public override string RequestFailed(string? error) => $"업데이트를 부탁하지 못했습니다: {error}";
    public override string NoReconnect => "서버가 새 버전으로 다시 연결되지 않았습니다. 서버 컴퓨터에서 서버가 켜져 있는지 확인하세요";
    public override string DownloadingUpdate(string? version, int percent) => $"새 버전 {version}을 받는 중 ({percent}%)";
    public override string UpdateReady(string? version) => $"새 버전 {version}을 받았습니다 · 누르면 다시 시작합니다";
    public override string UpdateAvailable(string? version, string? current) => $"새 버전 {version} 사용 가능 (지금 {current})";
    public override string Restart => "다시 시작";
    public override string Update => "업데이트";
    public override string Unavailable(string? current) => $"Carrij {current} · 설치 파일로 설치하지 않아 업데이트를 확인하지 않습니다";
    public override string CheckingUpdate(string? current) => $"Carrij {current} · 확인하는 중";
    public override string UpToDate(string? current) => $"Carrij {current} · 최신 버전입니다";
    public override string VersionAvailable(string? current, string? version) => $"Carrij {current} · 새 버전 {version}";
    public override string VersionDownloading(string? current, string? version, int percent) => $"Carrij {current} · {version} 받는 중 ({percent}%)";
    public override string VersionReady(string? current, string? version) => $"Carrij {current} · {version}을 받아 둠";
    public override string CheckUpdate => "업데이트 확인";
    public override string ReleaseNotesLink => "변경 사항 전체 보기";
}
