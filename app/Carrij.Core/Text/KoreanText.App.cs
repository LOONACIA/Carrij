namespace Carrij;

public sealed partial class KoreanText
{
    public override string UpdateCheckFailed => "업데이트를 확인하지 못했습니다";
    public override string UpdateDownloadFailed => "새 버전을 받지 못했습니다";
    public override string ShortcutError(string? error) => $"단축키 설정 오류: {error}";
    public override string SaveWarning => "설정을 저장하지 못함 (이번 실행에만 적용)";
    public override string HookFailed => "단축키를 등록하지 못함";
    public override string CheckSettings => "설정 파일 확인 필요";
    public override string PermissionsRestart => "권한을 반영하려고 Carrij를 다시 시작합니다";
    public override string RequestUpdate(string? name) => $"{(string.IsNullOrWhiteSpace(name) ? "다른 PC" : name)}에서 서버 업데이트를 요청했습니다";
    public override string CannotUpdate => "설치 파일로 설치하지 않은 Carrij라 여기서 업데이트할 수 없습니다.";
    public override string UpdateBoth => "눌러서 설정 창을 열고 '업데이트'를 누르면 Carrij와 서버가 함께 새 버전으로 바뀝니다.";
    public override string NewVersion(string? version) => $"Carrij 새 버전 {version} 사용 가능";
    public override string UpdateNotice => "눌러서 설정 창을 열고 '업데이트'를 누르면 받아서 다시 시작합니다.";
    public override string UpdateBlocked => "지금은 업데이트하지 않음";
    public override string SettingsMenu => "설정…";
    public override string QuitMenu => "Carrij 종료";
    public override string AlreadyRunningMac => "Carrij가 이미 실행 중입니다. 메뉴 막대의 Carrij 아이콘을 확인하세요.";
}
