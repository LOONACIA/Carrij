namespace Carrij;

public sealed partial class KoreanText
{
    public override string MacDenied => "마이크 접근이 허용되지 않았습니다. 시스템 설정 → 개인정보 보호 및 보안 → 마이크에서 Carrij를 허용하세요.";
    public override string MissingMic => "마이크를 찾을 수 없습니다.";
    public override string AlreadyRecording => "이미 녹음 중입니다.";
    public override string MacMicError(string? error) => $"마이크를 열 수 없습니다. {error}";
    public override string MicPrompt => "마이크 권한을 묻는 중입니다. 허용한 뒤 다시 눌러 주세요.";
    public override string NotRecording => "녹음 중이 아닙니다.";
    public override string MicStopped => "마이크 녹음이 멈췄습니다.";
    public override string MicDisconnected => "마이크 연결이 끊겼습니다.";
    public override string AudioQueueError(int status) => $"마이크를 열 수 없습니다 (AudioQueue {status}).";
    public override string HookStarted => "단축키 훅이 이미 시작됐습니다.";
    public override string HookInstallFailed => "단축키 훅을 설치하지 못했습니다.";
    public override string ClipboardFailed => "클립보드를 열 수 없습니다";
    public override string Copied => "클립보드에 복사함";
    public override string KeyHeld => "키가 눌려 있어 클립보드에 복사함";
    public override string CopiedMac => "클립보드에 복사함 (⌘V로 붙여넣기)";
    public override string Pasted => "붙여넣음";
    public override string NoPost => "키 입력 보내기 권한이 없어 클립보드에 복사함 (⌘V로 붙여넣기)";
    public override string SecureInput => "보안 입력 중이라 클립보드에 복사함 (⌘V로 붙여넣기)";
    public override string NoTarget => "입력할 창이 없어 클립보드에 복사함";
    public override string Accessibility => "손쉬운 사용";
    public override string AccessibilityHelp => "단축키를 알아채고 받아쓴 글을 붙여 넣습니다";
    public override string Monitoring => "입력 모니터링";
    public override string MonitoringHelp => "단축키를 누른 것을 알아챕니다. 켜면 macOS가 Carrij를 다시 엽니다";
    public override string Override => "시스템 및 앱 보호 기능 오버라이드";
    public override string OverrideHelp => "받아쓴 글을 붙여 넣습니다. ‘모든 앱’으로 허용하세요";
    public override string MissingPermissions(string? names) => $"단축키 권한 없음: {names}";
    public override string ProcessFailed(string? file) => $"프로세스를 시작하지 못했습니다: {file}";
    public override string NotExecutable(string? file) => $"실행 파일이 아닙니다: {file}";
    public override string CannotLaunch => "서버를 실행하지 못했습니다.";
    public override string ProcessErrno(string? file, int code) => $"프로세스를 시작하지 못했습니다: {file} (errno {code})";
    public override string Settings => "설정";
    public override string Exit => "종료";
    public override string AlreadyRunning => "Carrij가 이미 실행 중입니다. 트레이 아이콘을 확인하세요.";
    public override string NoInput => "마이크를 찾을 수 없습니다. Windows 소리 설정에서 입력 장치를 확인하세요.";
    public override string WinDenied => "마이크 접근이 거부됐습니다. Windows 설정 > 개인 정보 및 보안 > 마이크에서 데스크톱 앱의 마이크 접근을 허용하세요.";
    public override string MicBusy => "다른 앱이 마이크를 독점하고 있습니다.";
    public override string MicError(string? error) => $"마이크를 열 수 없습니다: {error}";
    public override string JobAssign => "프로세스를 Job Object에 넣지 못했습니다.";
    public override string JobCreate => "Job Object를 만들지 못했습니다.";
    public override string JobSetup => "Job Object를 설정하지 못했습니다.";
    public override string PipeFailed => "파이프를 만들지 못했습니다.";
    public override string KeyboardFailed => "키보드 훅을 설치하지 못했습니다.";
    public override string Elevated => "관리자 권한 창이라 클립보드에 복사함 (Ctrl+V로 붙여넣기)";
    public override string PasteBlocked => "붙여넣기 입력이 막혀 클립보드에 복사함";
}
