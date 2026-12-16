using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Voxt.Server;

internal enum ServerState { Starting, Loading, Ready, Error }

internal sealed record ServerStatus(ServerState State, string Message, string? Model = null, string? Device = null);

/// <summary>
/// 추론 서버를 자식 프로세스로 실행하고 상태를 추적한다.
/// stdout 첫 줄 `VOXT_LISTENING port=N`으로 포트를 받고, /health가 ready가 될 때까지 기다린다.
/// 예기치 않게 종료되면 다시 시작한다 (5분 안에 MaxAutoRestarts회까지).
/// </summary>
internal sealed partial class ServerHost : IDisposable
{
    private static readonly TimeSpan PortTimeout = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan RestartWindow = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan RediscoverInterval = TimeSpan.FromSeconds(30);

    private readonly ServerSettings _settings;
    private readonly TranscriptionClient _client;
    private readonly Queue<DateTime> _restarts = new();
    private readonly Lock _gate = new();
    private CancellationTokenSource _cts = new();
    private ChildProcess? _child;
    private string? _lastServerError;

    public ServerHost(ServerSettings settings, TranscriptionClient client)
    {
        _settings = settings;
        _client = client;
    }

    /// <summary>상태가 바뀔 때. 스레드 풀에서 불린다.</summary>
    public event Action<ServerStatus>? StatusChanged;

    /// <summary>페어링한 원격 서버를 새 주소에서 찾았을 때 (설정에 저장하라고). 스레드 풀에서 불린다.</summary>
    public event Action<string>? ExternalAddressChanged;

    public ServerStatus Status { get; private set; } = new(ServerState.Starting, "서버 시작 중");

    public ServerEndpoint? Endpoint { get; private set; }

    /// <summary>현재 서버 프로세스 트리의 PID (진단·테스트용).</summary>
    public IReadOnlyList<int> ProcessIds => _child?.GetJobProcessIds() ?? [];

    public void Start()
    {
        CancellationToken ct;
        lock (_gate) ct = _cts.Token;
        _ = Task.Run(() => RunAsync(ct));
    }

    /// <summary>트레이의 "서버 다시 시작". 자동 재시작 횟수도 초기화한다.</summary>
    public void Restart()
    {
        lock (_gate)
        {
            _cts.Cancel();
            _cts.Dispose();
            _cts = new CancellationTokenSource();
            _child?.Dispose();
            _child = null;
            _restarts.Clear();
        }
        Endpoint = null;
        Start();
    }

    private async Task RunAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                bool restartable = !string.IsNullOrWhiteSpace(_settings.Url)
                    ? await RunExternalAsync(ct)
                    : await RunChildAsync(ct);
                if (!restartable || ct.IsCancellationRequested) return;

                var now = DateTime.UtcNow;
                while (_restarts.Count > 0 && now - _restarts.Peek() > RestartWindow) _restarts.Dequeue();
                if (_restarts.Count >= _settings.MaxAutoRestarts)
                {
                    SetStatus(ct, new ServerStatus(ServerState.Error,
                        $"서버가 반복해서 종료돼 자동 재시작을 멈췄습니다. {_lastServerError}".Trim()));
                    return;
                }
                _restarts.Enqueue(now);
                Log.Warn($"서버를 다시 시작합니다 ({_restarts.Count}/{_settings.MaxAutoRestarts})");
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Log.Error("서버 관리 오류", ex);
            SetStatus(ct, new ServerStatus(ServerState.Error, $"서버 관리 오류: {ex.Message}"));
        }
    }

    /// <returns>자동 재시작할 만한 종료면 true.</returns>
    private async Task<bool> RunChildAsync(CancellationToken ct)
    {
        var dir = FindServerDirectory(_settings.Directory);
        if (dir is null)
        {
            SetStatus(ct, new ServerStatus(ServerState.Error,
                "server 폴더를 찾을 수 없습니다. settings.json의 server.directory에 경로를 지정하세요."));
            return false;
        }
        var python = Path.Combine(dir, ".venv", "Scripts", "python.exe");
        if (!File.Exists(python))
        {
            SetStatus(ct, new ServerStatus(ServerState.Error, $"{python}이 없습니다. server 폴더에서 `uv sync`를 먼저 실행하세요."));
            return false;
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var portTcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var args = new List<string> { "-m", "voxt_server", "--model", _settings.Model, "--device", _settings.Device };
        if (_settings.Threads is int threads) args.AddRange(["--threads", threads.ToString()]);
        var env = new Dictionary<string, string>
        {
            ["VOXT_TOKEN"] = token,
            ["PYTHONUNBUFFERED"] = "1",
            ["PYTHONIOENCODING"] = "utf-8",
            ["PYTHONUTF8"] = "1",
        };

        SetStatus(ct, new ServerStatus(ServerState.Starting, "서버 시작 중"));
        Log.Info($"서버 실행: {python} {string.Join(' ', args)} (cwd {dir})");
        _lastServerError = null;
        ChildProcess child;
        try
        {
            child = ChildProcess.Start(python, args, dir, env,
                onStdout: line =>
                {
                    var m = ListeningLine().Match(line);
                    if (m.Success) portTcs.TrySetResult(int.Parse(m.Groups[1].Value));
                    else Log.Server(line);
                },
                onStderr: line =>
                {
                    Log.Server(line);
                    if (line.Contains("Error", StringComparison.Ordinal) || line.StartsWith("VOXT_TOKEN", StringComparison.Ordinal))
                        _lastServerError = line.Trim();
                });
        }
        catch (Exception ex)
        {
            SetStatus(ct, new ServerStatus(ServerState.Error, $"서버를 실행하지 못했습니다: {ex.Message}"));
            return false;
        }
        lock (_gate)
        {
            if (ct.IsCancellationRequested)
            {
                child.Dispose();
                return false;
            }
            _child = child;
        }

        try
        {
            var first = await Task.WhenAny(portTcs.Task, child.Exited, Task.Delay(PortTimeout, ct));
            ct.ThrowIfCancellationRequested();
            if (first != portTcs.Task)
            {
                var reason = first == child.Exited ? $"서버가 시작 중에 종료됐습니다. {_lastServerError}" : "서버가 포트를 알리지 않았습니다.";
                SetStatus(ct, new ServerStatus(ServerState.Error, reason.Trim()));
                return first == child.Exited;
            }

            var endpoint = new ServerEndpoint(new Uri($"http://127.0.0.1:{portTcs.Task.Result}/"), token);
            Endpoint = endpoint;
            SetStatus(ct, new ServerStatus(ServerState.Loading, "모델 로딩 중"));

            while (true)
            {
                if (child.Exited.IsCompleted) break;
                ServerHealth health;
                try
                {
                    health = await _client.GetHealthAsync(endpoint, ct);
                }
                catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !ct.IsCancellationRequested)
                {
                    await Task.Delay(500, ct);
                    continue;
                }
                if (health.Status == "ready")
                {
                    SetStatus(ct, new ServerStatus(ServerState.Ready, "준비됨", health.Model, health.Device));
                    break;
                }
                if (health.Status == "error")
                {
                    // 같은 설정으로 다시 시작해도 실패하므로 자동 재시작하지 않는다
                    SetStatus(ct, new ServerStatus(ServerState.Error, $"모델 로딩 실패: {health.Error}"));
                    await child.Exited.WaitAsync(ct);
                    return false;
                }
                await Task.Delay(500, ct);
            }

            int code = await child.Exited.WaitAsync(ct);
            Endpoint = null;
            Log.Warn($"서버가 종료됨 (코드 {code})");
            SetStatus(ct, new ServerStatus(ServerState.Error, $"서버가 종료됐습니다 (코드 {code}). {_lastServerError}".Trim()));
            return true;
        }
        finally
        {
            lock (_gate)
            {
                if (_child == child)
                {
                    _child = null;
                    child.Dispose();
                }
            }
        }
    }

    /// <summary>
    /// 설정의 외부 서버에 연결한다. 응답이 끊기면 상태만 바꾸고 계속 확인한다.
    /// 페어링한 서버(<see cref="ServerSettings.Id"/>)에 연결이 안 되면 mDNS로 같은 ID를 찾아 새 주소로 옮긴다 (IP가 바뀐 경우).
    /// </summary>
    private async Task<bool> RunExternalAsync(CancellationToken ct)
    {
        Uri baseUri;
        try
        {
            baseUri = new Uri(_settings.Url!.TrimEnd('/') + "/");
        }
        catch (UriFormatException)
        {
            SetStatus(ct, new ServerStatus(ServerState.Error, $"서버 주소 형식이 잘못됐습니다: {_settings.Url}"));
            return false;
        }
        var endpoint = new ServerEndpoint(baseUri, _settings.Token);
        Endpoint = endpoint;
        int failures = 0;
        var lastDiscovery = DateTime.MinValue;
        // 조사가 이름의 받침에 따라 달라지지 않게 "서버(이름)" 꼴로 쓴다
        string label = string.IsNullOrWhiteSpace(_settings.Name) ? "원격 서버" : $"서버({_settings.Name})";
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var health = await _client.GetHealthAsync(endpoint, ct);
                var status = health.Status switch
                {
                    "ready" => new ServerStatus(ServerState.Ready, "준비됨 (원격 서버)", health.Model, health.Device),
                    "error" => new ServerStatus(ServerState.Error, $"원격 서버 모델 로딩 실패: {health.Error}"),
                    _ => new ServerStatus(ServerState.Loading, "원격 서버 모델 로딩 중"),
                };
                if (status != Status) SetStatus(ct, status);
                failures = 0;
            }
            catch (ServerRejectedException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Unauthorized && !ct.IsCancellationRequested)
            {
                var status = new ServerStatus(ServerState.Error, string.IsNullOrEmpty(_settings.Id)
                    ? $"{label}가 토큰을 받지 않습니다: {ex.Message}"
                    : $"{label}와의 연결이 해제됐습니다. 설정 창의 '음성 인식 서버'에서 다시 페어링해 주세요.");
                if (status != Status) SetStatus(ct, status);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                var status = new ServerStatus(ServerState.Error, $"{label}에 연결할 수 없습니다: {TranscriptionClient.DescribeError(ex)}");
                if (status != Status) SetStatus(ct, status);
                failures++;
                if (failures >= 2 && !string.IsNullOrEmpty(_settings.Id) && DateTime.UtcNow - lastDiscovery > RediscoverInterval)
                {
                    lastDiscovery = DateTime.UtcNow;
                    var found = await ServerDiscovery.FindByIdAsync(_settings.Id, TimeSpan.FromSeconds(5), ct);
                    if (found is not null && found.BaseUri != endpoint.BaseUri)
                    {
                        Log.Info($"서버 주소가 바뀜: {endpoint.BaseUri} → {found.BaseUri}");
                        endpoint = endpoint with { BaseUri = found.BaseUri };
                        Endpoint = endpoint;
                        ExternalAddressChanged?.Invoke(found.BaseUri.GetLeftPart(UriPartial.Authority));
                        continue; // 새 주소로 바로 확인
                    }
                }
            }
            await Task.Delay(Status.State == ServerState.Ready ? 5000 : 1000, ct);
        }
        return false;
    }

    private void SetStatus(CancellationToken ct, ServerStatus status)
    {
        if (ct.IsCancellationRequested) return;
        Status = status;
        Log.Info($"서버 상태: {status.State} {status.Message} {status.Model} {status.Device}".TrimEnd());
        StatusChanged?.Invoke(status);
    }

    internal static string? FindServerDirectory(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
            return Path.GetFullPath(Environment.ExpandEnvironmentVariables(configured));
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "server");
            if (File.Exists(Path.Combine(candidate, "voxt_server", "__main__.py"))) return candidate;
        }
        return null;
    }

    [GeneratedRegex(@"^VOXT_LISTENING port=(\d+)\s*$")]
    private static partial Regex ListeningLine();

    public void Dispose()
    {
        lock (_gate)
        {
            _cts.Cancel();
            _child?.Dispose();
            _child = null;
        }
    }
}
