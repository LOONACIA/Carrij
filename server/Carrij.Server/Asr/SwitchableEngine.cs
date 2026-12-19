namespace Carrij.Server.Asr;

/// <summary>
/// 원격 서버의 모델을 실행 중에 바꾼다 (설계 §6.7 <c>POST /v1/model</c>). 새 모델을 만들어 로딩(없으면 받기)을 시작하고,
/// 옛 모델은 돌던 받아쓰기가 끝나면 닫아 메모리를 돌려준다. 바꾸는 동안 상태는 새 모델의 loading.
/// </summary>
internal sealed class SwitchableEngine(string model, Func<string, IAsrEngine> create) : IAsrEngine
{
    /// <summary>앱이 고를 수 있는 모델 (ModelStore의 별칭).</summary>
    public static readonly IReadOnlyList<string> Choices = [.. ModelStore.Catalog.Select(m => m.Alias)];

    private readonly Lock _gate = new();
    private IAsrEngine _current = create(model);

    public string Model { get; private set; } = model;

    /// <summary>바꾼 뒤 (mDNS TXT의 model을 고친다).</summary>
    public event Action<string>? Switched;

    public string Status => _current.Status;
    public void StartLoading() => _current.StartLoading();

    public Transcription Transcribe(float[] audio, string language, string mode, CancellationToken ct = default) =>
        _current.Transcribe(audio, language, mode, ct);

    public EngineHealth Health() => _current.Health();

    /// <summary>
    /// <paramref name="next"/>로 바꾼다. 이미 그 모델이면(오류로 멈춘 것은 빼고) 아무것도 하지 않고 false.
    /// </summary>
    public bool Switch(string next)
    {
        IAsrEngine old;
        lock (_gate)
        {
            if (string.Equals(next, Model, StringComparison.OrdinalIgnoreCase) && _current.Status != "error") return false;
            old = _current;
            _current = create(next);
            Model = next;
            _current.StartLoading();
        }
        Log.Info($"모델을 바꿉니다: {next}");
        _ = Task.Run(old.Dispose); // 돌던 받아쓰기가 끝날 때까지 기다리므로 요청 스레드에서 하지 않는다
        Switched?.Invoke(next);
        return true;
    }

    public void Dispose() => _current.Dispose();
}
