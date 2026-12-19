namespace Carrij;

public sealed partial class KoreanText
{
    public override string RemoveDevice => "끊기";
    public override string DisconnectName(string? name) => $"{name} 연결 끊기";
    public override string ApproveFirewall => "관리자 확인 창에서 '예'를 누르면 방화벽을 열고 공유합니다";
    public override string FirewallCanceled => "방화벽을 열지 못해 공유하지 않았습니다 (관리자 확인을 취소함)";
    public override string PublicNetwork(string? networks) => $"지금 네트워크('{networks}')가 공용이라 다른 PC가 닿지 못합니다 · Windows 설정 → 네트워크 및 인터넷에서 '개인 네트워크'로 바꾸세요";
    public override string ShareLocalOnly => $"{ThisDevice}에서 서버를 실행할 때만 공유할 수 있습니다";
    public override string ShareHelp => $"같은 네트워크의 다른 PC도 {ThisDevice}의 서버로 받아씁니다. 켤 때 방화벽 때문에 관리자 확인을 한 번 묻습니다";
    public override string CodeFailed(string? error) => $"코드를 만들지 못했습니다: {error}";
    public override string CodeName(string? code) => $"연결 코드 {code}";
    public override string CodeHelp(string? name, int minutes) => $"다른 PC에서 '원격 서버 → 찾기 → {name} → 연결'을 누르고 이 숫자를 입력하세요 · {minutes}분 남음";
    public override string CodeExpired => "코드가 만료됐습니다 · 'PC 연결'을 다시 누르세요";
    public override string Added(string? names) => $"연결됨: {names}";
    public override string DeviceListFailed => "연결한 PC를 확인하지 못했습니다";
    public override string LastSeen(DateTimeOffset date) => $"마지막 사용 {date:yyyy-MM-dd HH:mm}";
    public override string NeverUsed => "아직 쓰지 않음";
    public override string NoDevices => "아직 연결한 PC가 없습니다";
    public override string DeviceCount(int count) => $"연결한 PC {count}대";
    public override string DeviceRemoved(string? name) => $"{name}의 연결을 끊었습니다";
    public override string DisconnectFailed(string? error) => $"끊지 못했습니다: {error}";
}
