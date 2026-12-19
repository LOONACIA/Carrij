using System.Text.Json.Nodes;

namespace Carrij;

/// <summary>
/// 트레이와 설정 창이 함께 쓰는 설정 변경 창구. 바꾼 값은 메모리에 바로 적용하고,
/// 파일 저장은 잠깐 모아서 한다 (슬라이더를 끄는 동안 파일을 계속 쓰지 않도록).
/// UI 스레드에서만 쓴다.
/// </summary>
public sealed class SettingsService : IDisposable
{
    private readonly string _path;
    private readonly TimeSpan _saveDelay;
    private readonly ITimer? _saveTimer;
    private readonly Dictionary<string, (string[] Path, JsonNode? Value)> _pending = [];

    /// <param name="saveDelay">0이면 바로 저장한다 (테스트).</param>
    public SettingsService(AppSettings settings, string path, TimeSpan saveDelay,
        IUiDispatcher? dispatcher = null, TimeProvider? time = null)
    {
        InitialUiLanguage = settings.UiLanguage;
        Current = settings;
        _path = path;
        if (saveDelay > TimeSpan.Zero)
        {
            ArgumentNullException.ThrowIfNull(dispatcher);
            _saveDelay = saveDelay;
            _saveTimer = (time ?? TimeProvider.System).CreateTimer(_ => dispatcher.Post(Flush),
                null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    public void Dispose() => _saveTimer?.Dispose();

    public string InitialUiLanguage { get; }
    public AppSettings Current { get; }

    /// <summary>값이 바뀌었을 때 (열린 설정 창을 새로 고치는 데 쓴다).</summary>
    public event Action? Changed;

    /// <summary>설정 파일 저장에 실패했을 때. 값은 이번 실행에만 적용된 채로 남는다.</summary>
    public event Action<string>? SaveFailed;

    /// <summary>메모리의 설정을 바꾸고 파일 저장을 예약한다.</summary>
    /// <param name="keyPath">settings.json 안의 경로. 예: ["paste", "restoreDelayMs"]</param>
    public void Set(string[] keyPath, JsonNode? value, Action<AppSettings> apply)
    {
        apply(Current);
        _pending[string.Join('.', keyPath)] = (keyPath, value);
        if (_saveTimer is null)
        {
            Flush();
        }
        else
        {
            _saveTimer.Change(_saveDelay, Timeout.InfiniteTimeSpan);
        }
        Changed?.Invoke();
    }

    /// <summary>예약된 저장을 지금 한다 (종료할 때도 부른다).</summary>
    public void Flush()
    {
        _saveTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        if (_pending.Count == 0) return;
        var items = _pending.Values.ToList();
        _pending.Clear();
        string? firstError = null;
        foreach (var (path, value) in items)
        {
            string key = string.Join('.', path);
            if (SettingsStore.TrySaveValue(_path, path, value?.DeepClone(), out var error))
            {
                Log.Info($"설정 저장: {key} = {ForLog(path[^1], value)}");
            }
            else
            {
                Log.Warn($"설정 저장 실패 ({key}): {error}");
                firstError ??= error;
            }
        }
        if (firstError is not null) SaveFailed?.Invoke(firstError);
    }

    /// <summary>
    /// 로그에 쓸 값. 기기 토큰은 그 서버에 접속하는 열쇠라 남기지 않는다 (로그는 문제를 알릴 때 남에게 보낼 수 있다).
    /// <c>server.remembered</c>처럼 토큰이 든 객체를 통째로 저장할 때도 안쪽의 <c>token</c>을 가린다.
    /// </summary>
    internal static string ForLog(string key, JsonNode? value)
    {
        if (value is null) return "null";
        if (IsSecret(key)) return "(가림)";
        var copy = value.DeepClone();
        Redact(copy);
        return copy.ToJsonString();

        static bool IsSecret(string name) => name.Equals("token", StringComparison.OrdinalIgnoreCase);
        static void Redact(JsonNode? node)
        {
            switch (node)
            {
                case JsonObject obj:
                    foreach (var name in obj.Select(p => p.Key).ToList())
                        if (IsSecret(name) && obj[name] is not null) obj[name] = "(가림)";
                        else Redact(obj[name]);
                    break;
                case JsonArray arr:
                    foreach (var item in arr) Redact(item);
                    break;
            }
        }
    }
}
