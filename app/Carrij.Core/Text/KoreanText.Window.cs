namespace Carrij;

public sealed partial class KoreanText
{
    public override string ChooseTitle => "어디서 받아쓸까요?";
    public override string ChooseHelp => "음성 인식 모델을 돌릴 곳을 고르세요. 나중에 설정 창에서 바꿀 수 있습니다.";
    public override string ConnectServer => "Carrij 서버에 연결";
    public override string Later => "나중에";
    public override string LaterHelp => "고르지 않고 닫습니다. 그동안은 받아쓸 수 없습니다";
    public override string ChooseModel => "어느 모델을 받을까요?";
    public override string ModelHelp => "처음 한 번 받습니다. 받는 동안은 받아쓸 수 없고, 나중에 설정 창의 모델 칸에서 바꾸거나 지울 수 있습니다.";
    public override string Back => "뒤로";
    public override string SettingsTitle => "Carrij 설정";
    public override string Close => "닫기";
    public override string Minimize => "최소화";
    public override string ChangeServerHelp => "누르면 음성 인식 서버를 바꿉니다";
    public override string ChangeServer => "음성 인식 서버 바꾸기";
    public override string StopDownload => "그만 받기";
    public override string StopDownloadHelp => "모델 받기를 멈춥니다. 받은 만큼은 남겨 두고 다음에 이어 받습니다";
    public override string SkipDownload => "원격 서버를 쓸 거면 받지 않아도 됩니다.";
    public override string Retry => "다시 시도";
    public override string RetryHelp => "서버를 다시 띄웁니다 (받다 만 모델은 이어 받습니다)";
    public override string UpdateHelp => "새 버전을 받아 Carrij를 다시 시작합니다";
    public override string ServerUpdateHelp => "원격 서버가 새 버전을 받아 다시 시작합니다";
    public override string DictationShortcut => "받아쓰기 단축키";
    public override string PermissionsNeeded => "단축키를 쓰려면 권한이 필요합니다";
    public override string Allow => "허용하기";
    public override string Microphone => "마이크";
    public override string MicLevel => "마이크 음량 보기";
    public override string Dictation => "받아쓰기";
}
