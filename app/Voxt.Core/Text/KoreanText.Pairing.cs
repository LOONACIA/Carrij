namespace Voxt;

public sealed partial class KoreanText
{
    public override string PairTitle(string? name) => $"{name}와 연결";
    public override string PairLead(string? name) => $"{name}의 voxt 설정 창 → '같은 네트워크에 공유' → 'PC 연결'이 보여 주는 숫자 6자리:";
    public override string MaybeMac => "Mac 서버면 Mac 터미널에 이 명령을 붙여 넣어도 저절로 연결됩니다.";
    public override string MacCommand => "Mac 터미널에 이 명령을 붙여 넣으면 저절로 연결됩니다.";
    public override string Pairing => "페어링하는 중…";
    public override string LocalTitle => $"{ThisDevice}에서";
    public override string LocalDescription => $"모델을 {ToThisDevice} 받아 돌립니다. 다음에서 모델을 고릅니다.";
    public override string RemoteDescription => $"{ThisDeviceOr} 같은 네트워크에서 도는 voxt 서버에 연결하거나, 서버를 새로 설치합니다. 모델은 그 서버가 돌립니다.";
    public override string Recommended => $"{ThisDevice}에 추천";
    public override string Find => "찾기";
    public override string AlreadyHosting(string? name) => $"{ThisDeviceTopic} 이미 voxt 서버로 쓰이고 있습니다 (‘{name}’). 같은 모델을 한 번 더 올리지 않으려면 서버 목록에서 이 서버에 연결하세요.";
    public override string SearchNetworkError => "서버를 찾지 못했습니다 (네트워크 오류). 아래에 주소를 직접 입력해 보세요.";
    public override string SearchError => "찾기 오류";
    public override string Found(int count) => $"{count}대 찾음";
    public override string NotFound => "찾지 못함";
    public override string Searching => "찾는 중…";
    public override string FindAgain => "다시 찾기";
    public override string SearchProgress(int count) => $"{count}대 · 찾는 중…";
    public override string SearchCount(int count) => $"{count}대";
    public override string Looking => "같은 네트워크에서 voxt 서버를 찾고 있습니다.";
    public override string NoResults => $"찾은 서버가 없습니다. 서버가 켜져 있고 {WithThisDevice} 같은 공유기에 연결돼 있는지 확인하세요.";
    public override string FindHelp => "'찾기'를 누르면 같은 네트워크에서 voxt 서버를 찾습니다.";
    public override string Connect => "연결";
    public override string Repair => "다시 페어링";
    public override string ConfirmDisconnect => "정말 끊기";
    public override string Disconnect => "연결 끊기";
    public override string Unpaired(string? name) => $"{name}와 연결을 끊었습니다 · 서버를 골라 페어링하면 다시 연결됩니다";
    public override string UnpairedOld(string? name) => $"{ThisDevice}에서 {name}의 연결을 지웠습니다 · 예전 서버라 서버 목록에는 남아 있습니다 (Mac에서 pair --remove)";
    public override string UnpairedOffline(string? name) => $"{name}에 닿지 못해 {ThisDevice}에서만 연결을 지웠습니다 · 서버 목록에서 지우려면 Mac에서 pair --remove";
    public override string Disconnected => "연결을 끊었습니다";
    public override string PreviousServer => "이전 서버";
    public override string Reconnecting(string? name) => $"{name}에 다시 연결하는 중…";
    public override string NeedPairing => $"서버에서 {ThisDevice}의 연결이 해제돼 다시 페어링해야 합니다";
    public override string BadAddress => "주소 형식이 잘못됐습니다";
}
