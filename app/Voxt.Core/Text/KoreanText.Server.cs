namespace Voxt;

public sealed partial class KoreanText
{
    public override string ServerStarting => "서버 시작 중";
    public override string NoServer => "받아쓸 곳을 고르지 않음";
    public override string RestartLimit(string? error) => $"서버가 반복해서 종료돼 자동 재시작을 멈췄습니다. {error}";
    public override string ServerManagementError(string? error) => $"서버 관리 오류: {error}";
    public override string MissingServer(string? file) => $"서버 실행 파일({file})을 찾을 수 없습니다. {ServerFolder}가 있는지 확인하세요.";
    public override string LaunchFailed(string? error) => $"서버를 실행하지 못했습니다: {error}";
    public override string StartupExit(string? error) => $"서버가 시작 중에 종료됐습니다. {error}";
    public override string NoPort => "서버가 포트를 알리지 않았습니다.";
    public override string ModelLoading => "모델 로딩 중";
    public override string Ready => "준비됨";
    public override string LoadFailed(string? error) => $"모델 로딩 실패: {error}";
    public override string ModelDownloading(double doneGb, double totalGb, double percent) => $"모델 받는 중 ({doneGb:0.0}/{totalGb:0.0}GB, {percent:0}%)";
    public override string ServerExited(int code, string? error) => $"서버가 종료됐습니다 (코드 {code}). {error}";
    public override string InvalidServerUrl(string? url) => $"서버 주소 형식이 잘못됐습니다: {url}";
    public override string RemoteConnecting => "원격 서버에 연결하는 중";
    public override string RemoteServer => "원격 서버";
    public override string NamedServer(string? name) => $"서버({name})";
    public override string RemoteReady => "준비됨 (원격 서버)";
    public override string RemoteLoadFailed(string? error) => $"원격 서버 모델 로딩 실패: {error}";
    public override string RemoteDownload(double doneGb, double totalGb) => $"원격 서버 모델 받는 중 ({doneGb:0.0}/{totalGb:0.0}GB)";
    public override string RemoteLoading => "원격 서버 모델 로딩 중";
    public override string TokenRejected(string? server, string? error) => $"{server}가 토큰을 받지 않습니다: {error}";
    public override string ConnectionRevoked(string? server) => $"{server}와의 연결이 해제됐습니다. 설정 창의 '음성 인식 서버'에서 다시 페어링해 주세요.";
    public override string ConnectionFailed(string? server, string? error) => $"{server}에 연결할 수 없습니다: {error}";
    public override string ServerMissing => "서버 실행 파일을 찾지 못했습니다.";
    public override string DeleteExit(int code) => $"지우지 못했습니다 (코드 {code})";
    public override string CommandFailed(int code) => $"서버 명령이 실패했습니다 (코드 {code})";
    public override string PairUnsupported => "이 서버는 페어링을 지원하지 않습니다. 서버를 --remote로 실행했는지 확인하세요.";
    public override string OldModelServer => "이 서버는 모델을 바꾸거나 지울 수 없는 예전 버전입니다. 서버를 업데이트하세요.";
    public override string Timeout(double seconds) => $"받아쓰기 시간이 초과됐습니다 ({seconds:0}초).";
    public override string CannotConnect(string? error) => $"서버에 연결할 수 없습니다: {error}";
    public override string InvalidResponse => "서버 응답 형식이 잘못됐습니다.";
    public override string NoResponse => "응답이 없습니다 (시간 초과). 서버가 꺼져 있거나 네트워크가 끊겼을 수 있습니다.";
    public override string Refused => "서버가 꺼져 있거나 포트가 닫혀 있습니다 (연결 거부).";
    public override string HostMissing => "서버 주소를 찾을 수 없습니다.";
    public override string Unreachable => "서버까지 가는 네트워크가 없습니다.";
    public override string Reset => "서버가 연결을 끊었습니다.";
    public override string NetworkError(string? code) => $"네트워크 오류 ({code}).";
    public override string ResponseEnded => "서버가 응답 도중 연결을 끊었습니다.";
    public override string HttpError(int status) => $"서버 오류 ({status})";
}
