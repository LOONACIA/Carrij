namespace Carrij;

public sealed partial class KoreanText
{
    public override string CleanHelp => "군더더기를 정리해 읽기 좋게 받아씁니다";
    public override string VerbatimHelp => "말한 그대로 받아씁니다";
    public override string FromSettings(string? value) => $"설정 파일의 값을 씁니다: {value}";
    public override string AutoShort(double seconds, string? language) => $"알아서 감지합니다 · {seconds:0.#}초 미만은 {language}로";
    public override string AutoHelp => "말한 언어를 알아서 감지합니다";
    public override string KoreanHelp => "항상 한국어로 받아씁니다";
    public override string EnglishHelp => "항상 영어로 받아씁니다";
    public override string RequestModel(string? model) => $"서버에 {model}로 바꾸라고 보내는 중…";
    public override string SwitchFailed(string? error) => $"바꾸지 못했습니다: {error}";
    public override string Pending => "연결 전";
    public override string CheckingModel => "확인 중";
    public override string PendingHelp => "원격 서버에 연결되면 그 서버의 모델을 씁니다";
    public override string Preparing(string? model) => $"서버가 {model}을 준비하는 중입니다 (처음이면 받는 동안 받아쓸 수 없음)";
    public override string SharedModel => "공유하는 동안은 이 서버를 쓰는 모든 PC에 적용됩니다. 바꾸면 모델을 받아 다시 불러옵니다";
    public override string RemoteModel => "이 서버를 쓰는 모든 PC에 적용됩니다. 바꾸면 서버가 모델을 받아 다시 불러옵니다";
    public override string AccurateHelp => $"가장 정확합니다. {ThisDevice}에 GPU가 있으면 더 빠릅니다";
    public override string FastHelp => "가볍고 빠릅니다. 노트북에 알맞습니다";
}
