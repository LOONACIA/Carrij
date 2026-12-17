namespace Voxt;

public sealed partial class KoreanText
{
    public override string ApiUnauthorized => "토큰이 없거나 틀렸습니다.";
    public override string ApiLengthRequired => "Content-Length가 필요합니다.";
    public override string ApiRequestTooLarge => "요청이 너무 큽니다.";
    public override string ApiServerError => "서버 내부 오류입니다. 서버 로그를 확인하세요.";
    public override string ApiInvalidRequestError => "요청 형식이 잘못됐습니다.";
    public override string ApiNotADevice => "페어링한 기기의 토큰으로만 연결을 끊을 수 있습니다.";
    public override string ApiBusy => "받아쓰는 중입니다. 잠시 뒤 다시 하세요.";
    public override string ApiUpdateInProgress => "이미 업데이트하는 중입니다.";
    public override string ApiUpdateUnsupported => "이 서버는 앱에서 업데이트할 수 없습니다 (Mac에 서비스로 설치한 서버만). 서버 컴퓨터에서 설치 명령을 다시 실행하세요.";
    public override string ApiUpdateFailed(string? detail) => string.IsNullOrWhiteSpace(detail) ? "업데이트 실패" : $"업데이트 실패: {detail}";
    public override string ApiInvalidModel => "모델은 2.0, nano 중 하나여야 합니다.";
    public override string ApiStateBroken => "서버 상태를 저장하거나 읽지 못했습니다. 서버 로그를 확인하세요.";
    public override string ApiDeleteFailed => "모델 파일을 지우지 못했습니다 (바꾼 직전이면 잠시 뒤 다시). 서버 로그를 확인하세요.";
    public override string ApiModelNotReady => "모델이 준비되지 않았습니다.";
    public override string ApiInvalidAudio => "오디오 형식이 잘못됐습니다.";
    public override string ApiPairingClosed => "페어링이 열려 있지 않습니다. 서버 컴퓨터에서 pair 명령으로 코드를 받으세요.";
    public override string ApiPairingExpired => "코드가 만료됐습니다. pair 명령을 다시 실행하세요.";
    public override string ApiPairingLocked => "코드가 여러 번 틀려 폐기했습니다. pair 명령을 다시 실행하세요.";
    public override string ApiPairingWrongCode => "코드가 틀렸습니다.";
}
