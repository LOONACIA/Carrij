namespace Carrij;

public sealed partial class KoreanText
{
    public override string Model => "모델";
    public override string Language => "언어";
    public override string Mode => "받아쓰기 방식";
    public override string Behavior => "동작";
    public override string AutoPaste => "받아쓴 내용 바로 붙여넣기";
    public override string PasteHelp => "끄면 클립보드에만 넣습니다";
    public override string Restore => "원래 클립보드 되돌리기";
    public override string More => "더 보기";
    public override string FineTune => "세부 조정";
    public override string TuneHelp => "길게 누름 기준, 녹음 길이, 짧은 녹음, 클립보드 되돌리기 대기";
    public override string HoldTime => "길게 누름 기준";
    public override string HoldTimeHelp => "이보다 짧게 눌렀다 떼면 다시 누를 때까지 받아씁니다";
    public override string MaxLength => "최대 녹음 길이";
    public override string MaxLengthHelp => "이 길이가 되면 녹음을 멈추고 받아씁니다";
    public override string MinLength => "최소 녹음 길이";
    public override string MinLengthHelp => "이보다 짧으면 실수로 누른 것으로 보고 버립니다";
    public override string ShortThreshold => "짧은 녹음 기준";
    public override string ShortLanguage => "짧은 녹음 언어";
    public override string RestoreDelay => "클립보드 되돌리기 전 대기";
    public override string Advanced => "고급";
    public override string AdvancedHelp => "문제 해결, 실행 장치, 화면 언어, 받은 모델 지우기, 버전, settings.json";
    public override string ComputeDevice => "실행 장치";
    public override string Cpu => "CPU";
    public override string DeviceAutoHelp => "GPU가 있으면 GPU로, 없거나 쓸 수 없으면 CPU로 받아씁니다. 바꾸면 그 장치에 맞는 모델 파일을 받습니다";
    public override string DeviceCpuHelp => "늘 CPU로 받아씁니다. 내장 그래픽이 CPU보다 느릴 때 고릅니다. 바꾸면 그 장치에 맞는 모델 파일을 받습니다";
    public override string DeviceRemoteHelp => "원격 서버를 쓰는 동안은 그 서버가 정합니다";
    public override string Troubleshoot => "문제가 생겼을 때";
    public override string TroubleshootHelp => "받아쓰기가 멈추면 서버를 다시 띄우거나 로그를 봅니다";
    public override string RestartServer => "서버 다시 시작";
    public override string LogFolder => "로그 폴더";
    public override string Refresh => "다시 보기";
    public override string Version => "버전";
    public override string OtherSettings => "나머지 설정";
    public override string SettingsHelp => "서버 폴더·스레드 수·시간 제한 등은 설정 파일에서 바꿉니다";
    public override string OpenSettings => "settings.json 열기";
    public override string On => "켬";
    public override string Decrease => "줄이기";
    public override string Increase => "늘리기";
}
