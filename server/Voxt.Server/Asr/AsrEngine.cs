namespace Voxt.Server.Asr;

internal sealed class ModelException(ServerText text, bool retryable = false) : Exception(text.Korean)
{
    public ServerText Text { get; } = text;
    public bool Retryable { get; } = retryable;
}

internal sealed record Transcription(string Text, double ProcessingS);

/// <summary><c>GET /health</c>의 모델 부분. 키 이름은 예전 Python 서버와 같다 (앱이 그대로 읽는다).</summary>
internal sealed record EngineHealth(string Status, string Model, string? Device, string? Dtype, double? LoadS, ServerText? Error,
    DownloadProgress? Download = null);

/// <summary>모델 파일을 받는 중일 때만 (설계 §6.7 /health).</summary>
internal sealed record DownloadProgress(long Done, long Total);

/// <summary>status: loading → ready | error. <see cref="Transcribe"/>는 ready일 때만 부른다. 추론은 한 번에 한 건.</summary>
internal interface IAsrEngine : IDisposable
{
    string Status { get; }
    void StartLoading();
    /// <param name="ct">요청이 끊기면(앱이 시간 초과로 포기) 차례를 기다리거나 조각 사이·디코딩 중에 멈춘다. 다음 요청이 뒤에서 기다리지 않게.</param>
    Transcription Transcribe(float[] audio, string language, string mode, CancellationToken ct = default);
    EngineHealth Health();
}

/// <summary>
/// <c>--model fake</c>: 모델 없이 곧바로 뜨는 가짜 엔진 (확인용 하네스, AGENTS.md).
/// 잠깐 로딩한 척한 뒤, 받은 오디오의 길이·언어·방식을 적은 문장을 돌려준다.
/// </summary>
internal sealed class FakeAsrEngine(double loadS = 1.0, string label = FakeAsrEngine.Name) : IAsrEngine
{
    public const string Name = "fake";

    public void Dispose() => Status = "disposed";

    public string Status { get; private set; } = "loading";

    public void StartLoading() => _ = Task.Delay(TimeSpan.FromSeconds(loadS)).ContinueWith(_ =>
    {
        Status = "ready";
        Log.Info("가짜 모델 준비 (--model fake)");
    });

    public Transcription Transcribe(float[] audio, string language, string mode, CancellationToken ct = default)
    {
        if (Status != "ready") throw new InvalidOperationException($"모델이 준비되지 않았습니다 ({Status}).");
        return new Transcription($"가짜 받아쓰기 {audio.Length / 16000.0:0.0}초 ({language}, {mode}, {label})", 0);
    }

    /// <summary>모델 바꾸기(<see cref="SwitchableEngine"/>)를 가짜로 확인할 때는 고른 이름을 모델로 알린다 (예: "nano").</summary>
    public EngineHealth Health() => new(Status, label, "cpu", null, Status == "ready" ? loadS : null, null);
}
