using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Voxt.Client;

/// <summary>Off: 원격 서버도 이 PC도 고르지 않아 서버가 없다 (처음 실행에 모델 받기를 미뤘거나 "그만 받기").</summary>
public enum ServerState { Starting, Loading, Ready, Error, Off }

/// <param name="Downloading">이 PC의 서버가 모델 파일을 받는 중 ("그만 받기"를 보일 때).</param>
/// <param name="Revoked">원격 서버가 이 PC의 토큰을 받지 않는다 (서버에서 연결을 해제함): 다시 페어링해야 한다.</param>
/// <param name="Version">원격 서버의 버전 (<c>/health</c>의 <c>version</c>). 이 PC의 서버나 버전을 보내지 않는 옛 서버면 null.</param>
/// <param name="UpdateMode">원격 서버를 어떻게 업데이트하는지 (<c>/health</c>의 <c>update</c>). 옛 서버면 null.</param>
public sealed record ServerStatus(ServerState State, string Message, string? Model = null, string? Device = null, bool Downloading = false,
    bool Revoked = false, string? Version = null, string? UpdateMode = null);

/// <summary>이 PC에 모델을 다 받아 두었는지와 더 받을 바이트 (<c>voxt-server model-status</c>).</summary>
/// <param name="Installed">이 PC에 받아 둔(받다 만 것 포함) 모델과 크기. 옛 서버 실행 파일은 알려 주지 않아 빈 목록.</param>
/// <summary>공유하는 서버에 다른 PC를 연결할 코드.</summary>
public sealed record PairingCode(string Code, DateTimeOffset Expires);

/// <summary>공유하는 서버에 페어링한 PC.</summary>
public sealed record PairedDevice(string Id, string Name, DateTimeOffset? LastSeen);

public sealed record LocalModelStatus(string Model, bool Ready, long DownloadBytes, IReadOnlyList<InstalledModel> Installed);

/// <summary>
/// 추론 서버를 자식 프로세스로 실행하고 상태를 추적한다.
/// stdout 첫 줄 `VOXT_LISTENING port=N`으로 포트를 받고, /health가 ready가 될 때까지 기다린다.
/// 예기치 않게 종료되면 다시 시작한다 (5분 안에 MaxAutoRestarts회까지).
/// </summary>
public sealed partial class ServerHost : IDisposable
{
    private static readonly TimeSpan PortTimeout = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan RestartWindow = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan RediscoverInterval = TimeSpan.FromSeconds(30);

    private readonly ServerSettings _settings;
    private readonly TranscriptionClient _client;
    private readonly IServerProcessLauncher _launcher;
    private readonly ServerDiscovery _discovery;
    private readonly Queue<DateTime> _restarts = new();
    private readonly Lock _gate = new();
    private CancellationTokenSource _cts = new();
    private IServerProcess? _child;
    private string? _lastServerError;

    public ServerHost(ServerSettings settings, TranscriptionClient client, IServerProcessLauncher launcher, ServerDiscovery discovery)
    {
        _settings = settings;
        _client = client;
        _launcher = launcher;
        _discovery = discovery;
    }

    /// <summary>상태가 바뀔 때. 스레드 풀에서 불린다.</summary>
    public event Action<ServerStatus>? StatusChanged;

    /// <summary>공유하는 서버에 다른 PC가 업데이트를 부탁했을 때 (그 PC의 이름). 스레드 풀에서 불린다.</summary>
    public event Action<string>? UpdateRequested;

    /// <summary>다른 PC에서 쓰는 원격 서버 포트 (공유할 때 고정, 방화벽 규칙도 이 포트).</summary>
    public const int SharePort = ServerDiscovery.DefaultPort;

    /// <summary>페어링한 원격 서버를 새 주소에서 찾았을 때 (설정에 저장하라고). 스레드 풀에서 불린다.</summary>
    public event Action<string>? ExternalAddressChanged;

    public ServerStatus Status { get; private set; } = new(ServerState.Starting, UiText.Current.ServerStarting);

    public ServerEndpoint? Endpoint { get; private set; }

    /// <summary>현재 서버 프로세스 트리의 PID (진단·테스트용).</summary>
    public IReadOnlyList<int> ProcessIds => _child?.GetProcessIds() ?? [];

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
        if (string.IsNullOrWhiteSpace(_settings.Url) && !_settings.RunLocal)
        {
            Endpoint = null;
            SetStatus(ct, new ServerStatus(ServerState.Off, UiText.Current.NoServer));
            return;
        }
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
                        UiText.Current.RestartLimit(_lastServerError).Trim()));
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
            SetStatus(ct, new ServerStatus(ServerState.Error, UiText.Current.ServerManagementError(ex.Message)));
        }
    }

    /// <returns>자동 재시작할 만한 종료면 true.</returns>
    private async Task<bool> RunChildAsync(CancellationToken ct)
    {
        var exe = FindServerExecutable(_settings.Directory);
        if (exe is null)
        {
            SetStatus(ct, new ServerStatus(ServerState.Error,
                UiText.Current.MissingServer(ServerExeName)));
            return false;
        }
        var dir = Path.GetDirectoryName(exe)!;

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var portTcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var args = new List<string> { "--model", _settings.Model, "--device", _settings.Device };
        if (_settings.Threads is int threads) args.AddRange(["--threads", threads.ToString()]);
        // 공유: 다른 PC가 찾고 페어링하는 원격 서버로. 이 PC는 실행별 토큰으로 그대로 붙는다 (설계 §6.7)
        if (_settings.Share) args.AddRange(["--remote", "--hosted", "--port", SharePort.ToString()]);
        var env = new Dictionary<string, string> { ["VOXT_TOKEN"] = token, ["VOXT_LANG"] = UiText.Current.LanguageCode };

        SetStatus(ct, new ServerStatus(ServerState.Starting, UiText.Current.ServerStarting));
        Log.Info($"서버 실행: {exe} {string.Join(' ', args)}");
        _lastServerError = null;
        IServerProcess child;
        try
        {
            child = _launcher.Start(exe, args, dir, env,
                onStdout: line =>
                {
                    var m = ListeningLine().Match(line);
                    if (m.Success) portTcs.TrySetResult(int.Parse(m.Groups[1].Value));
                    else if (UpdateRequestLine().Match(line) is { Success: true } u)
                    {
                        Log.Info($"다른 PC가 서버 업데이트를 요청함: {u.Groups[1].Value}");
                        UpdateRequested?.Invoke(u.Groups[1].Value.Trim());
                    }
                    else Log.Server(line);
                },
                onStderr: line =>
                {
                    Log.Server(line);
                    // 로그 줄은 "시각 수준 voxt: 메시지". 수준 없이 바로 나온 줄은 시작 전 오류(옵션·포트 등)
                    if (line.Contains(" ERROR ", StringComparison.Ordinal)
                        || (!TimestampedLine().IsMatch(line) && line.Length > 0 && !char.IsWhiteSpace(line[0]))) // 들여쓴 줄은 스택 추적
                        _lastServerError = TimestampedLine().Replace(line, "").Trim();
                });
        }
        catch (Exception ex)
        {
            SetStatus(ct, new ServerStatus(ServerState.Error, UiText.Current.LaunchFailed(ex.Message)));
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
                var reason = first == child.Exited ? UiText.Current.StartupExit(_lastServerError) : UiText.Current.NoPort;
                SetStatus(ct, new ServerStatus(ServerState.Error, reason.Trim()));
                return first == child.Exited;
            }

            var endpoint = new ServerEndpoint(new Uri($"http://127.0.0.1:{portTcs.Task.Result}/"), token);
            Endpoint = endpoint;
            SetStatus(ct, new ServerStatus(ServerState.Loading, UiText.Current.ModelLoading));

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
                    SetStatus(ct, new ServerStatus(ServerState.Ready, UiText.Current.Ready, health.Model, health.Device));
                    break;
                }
                if (health.Status == "error")
                {
                    // 같은 설정으로 다시 시작해도 실패하므로 자동 재시작하지 않는다
                    SetStatus(ct, new ServerStatus(ServerState.Error, UiText.Current.LoadFailed(health.Error)));
                    await child.Exited.WaitAsync(ct);
                    return false;
                }
                if (health.Download is { } d && d.Total > 0)
                {
                    // 첫 실행: 모델 파일을 받는 중 (설계 §6.7 /health의 download)
                    var downloading = new ServerStatus(ServerState.Loading,
                        UiText.Current.ModelDownloading(d.Done / 1e9, d.Total / 1e9, 100.0 * d.Done / d.Total), Downloading: true);
                    if (downloading != Status) SetStatus(ct, downloading);
                }
                else if (Status.State != ServerState.Loading || Status.Downloading)
                    SetStatus(ct, new ServerStatus(ServerState.Loading, UiText.Current.ModelLoading));
                await Task.Delay(500, ct);
            }

            int code = await child.Exited.WaitAsync(ct);
            Endpoint = null;
            Log.Warn($"서버가 종료됨 (코드 {code})");
            SetStatus(ct, new ServerStatus(ServerState.Error, UiText.Current.ServerExited(code, _lastServerError).Trim()));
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
            SetStatus(ct, new ServerStatus(ServerState.Error, UiText.Current.InvalidServerUrl(_settings.Url)));
            return false;
        }
        // 첫 응답 전에는 이전 서버(로컬이나 옛 주소)의 "준비됨"이 남지 않게 한다 (그사이 녹음하면 확인 안 된 서버로 간다)
        SetStatus(ct, new ServerStatus(ServerState.Starting, UiText.Current.RemoteConnecting));
        var endpoint = new ServerEndpoint(baseUri, _settings.Token);
        Endpoint = endpoint;
        int failures = 0;
        var lastDiscovery = DateTime.MinValue;
        // 조사가 이름의 받침에 따라 달라지지 않게 "서버(이름)" 꼴로 쓴다
        string label = string.IsNullOrWhiteSpace(_settings.Name) ? UiText.Current.RemoteServer : UiText.Current.NamedServer(_settings.Name);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var health = await _client.GetHealthAsync(endpoint, ct);
                var status = health.Status switch
                {
                    "ready" => new ServerStatus(ServerState.Ready, UiText.Current.RemoteReady, health.Model, health.Device),
                    "error" => new ServerStatus(ServerState.Error, UiText.Current.RemoteLoadFailed(health.Error)),
                    _ => new ServerStatus(ServerState.Loading, health.Download is { Total: > 0 } d
                        ? UiText.Current.RemoteDownload(d.Done / 1e9, d.Total / 1e9)
                        : UiText.Current.RemoteLoading),
                } with { Version = health.Version, UpdateMode = health.Update };
                if (status != Status) SetStatus(ct, status);
                failures = 0;
            }
            catch (ServerRejectedException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Unauthorized && !ct.IsCancellationRequested)
            {
                var status = new ServerStatus(ServerState.Error, string.IsNullOrEmpty(_settings.Id)
                    ? UiText.Current.TokenRejected(label, ex.Message)
                    : UiText.Current.ConnectionRevoked(label)) { Revoked = true };
                if (status != Status) SetStatus(ct, status);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                var status = new ServerStatus(ServerState.Error, UiText.Current.ConnectionFailed(label, TranscriptionClient.DescribeError(ex)));
                if (status != Status) SetStatus(ct, status);
                failures++;
                if (failures >= 2 && !string.IsNullOrEmpty(_settings.Id) && DateTime.UtcNow - lastDiscovery > RediscoverInterval)
                {
                    lastDiscovery = DateTime.UtcNow;
                    var found = await _discovery.FindByIdAsync(_settings.Id, TimeSpan.FromSeconds(5), ct);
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

    internal void SetStatus(CancellationToken ct, ServerStatus status)
    {
        if (ct.IsCancellationRequested) return;
        Status = status;
        Log.Info($"서버 상태: {status.State} {status.Message} {status.Model} {status.Device}".TrimEnd());
        StatusChanged?.Invoke(status);
    }

    private static readonly string ServerExeName = OperatingSystem.IsWindows() ? "voxt-server.exe" : "voxt-server";

    /// <summary>
    /// 설정의 server.directory(서버 실행 파일이 있는 폴더)에 있으면 그것, 아니면 voxt.exe 옆 server 폴더.
    /// 예전 설정은 Python 서버 폴더를 가리킬 수 있어, 거기에 실행 파일이 없으면 기본 위치를 쓴다.
    /// </summary>
    /// <summary>
    /// 이 PC에 지금 설정의 모델이 다 있는지 서버 실행 파일에 묻는다 (0.3초쯤). 실행 파일이 없거나 답이 이상하면 null.
    /// </summary>
    /// <param name="model">이 모델을 받으려면 얼마나 받아야 하는지 (생략하면 설정의 모델). 받기 전에 모델을 고를 때 둘 다 묻는다.</param>
    public static async Task<LocalModelStatus?> QueryLocalModelAsync(ServerSettings settings, CancellationToken ct = default, string? model = null)
    {
        var exe = FindServerExecutable(settings.Directory);
        if (exe is null) return null;
        model ??= settings.Model;
        try
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe)
            {
                ArgumentList = { "model-status", "--model", model, "--device", settings.Device },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
            })!;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            var output = await p.StandardOutput.ReadToEndAsync(timeout.Token);
            await p.WaitForExitAsync(timeout.Token);
            if (p.ExitCode != 0) return null;
            using var doc = System.Text.Json.JsonDocument.Parse(output);
            var root = doc.RootElement;
            IReadOnlyList<InstalledModel> installed = root.TryGetProperty("installed", out var list) && list.ValueKind == System.Text.Json.JsonValueKind.Array
                ? [.. list.EnumerateArray().Select(m => new InstalledModel(m.GetProperty("model").GetString() ?? "?", m.GetProperty("bytes").GetInt64()))]
                : [];
            return new LocalModelStatus(model, root.GetProperty("ready").GetBoolean(), root.GetProperty("download_bytes").GetInt64(), installed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // 옛 서버(model-status 없음)·시간 초과 등: 모른다고 답한다
            Log.Warn($"모델 상태를 확인하지 못함: {ex.Message}");
            return null;
        }
    }

    /// <summary>이 PC에 받은 모델을 지운다 (<c>voxt-server model-delete</c>). 쓰는 중인 모델은 부르는 쪽이 막는다.</summary>
    public static async Task<bool> DeleteLocalModelAsync(ServerSettings settings, string model)
    {
        var exe = FindServerExecutable(settings.Directory) ?? throw new InvalidOperationException(UiText.Current.ServerMissing);
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe)
        {
            ArgumentList = { "model-delete", model },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
        })!;
        var output = p.StandardOutput.ReadToEndAsync();
        var error = await p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        if (p.ExitCode != 0) throw new IOException(string.IsNullOrWhiteSpace(error) ? UiText.Current.DeleteExit(p.ExitCode) : error.Trim());
        Log.Info($"이 PC의 받은 모델을 지움: {model} {(await output).Trim()}");
        return true;
    }

    internal static string? FindServerExecutable(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var exe = Path.Combine(Path.GetFullPath(Environment.ExpandEnvironmentVariables(configured)), ServerExeName);
            if (File.Exists(exe)) return exe;
            Log.Warn($"server.directory에 {ServerExeName}이 없어 기본 위치를 씁니다: {configured}");
        }
        var bundled = Path.Combine(AppContext.BaseDirectory, "server", ServerExeName);
        return File.Exists(bundled) ? bundled : null;
    }

    // ---------------- 공유하는 서버의 페어링 (서버 실행 파일의 pair 명령, 설계 §6.7) ----------------

    /// <summary>다른 PC를 연결할 코드를 연다 (5분). 서버가 꺼져 있어도 상태 폴더에 쓴다.</summary>
    public static async Task<PairingCode> OpenPairingAsync(ServerSettings settings, CancellationToken ct = default)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(await RunServerCommandAsync(settings, ["pair", "--open", "--json"], ct));
        var root = doc.RootElement;
        return new PairingCode(root.GetProperty("code").GetString()!, DateTimeOffset.FromUnixTimeSeconds(root.GetProperty("expires").GetInt64()));
    }

    /// <summary>이 PC의 서버에 페어링한 PC 목록.</summary>
    public static async Task<IReadOnlyList<PairedDevice>> ListPairedAsync(ServerSettings settings, CancellationToken ct = default)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(await RunServerCommandAsync(settings, ["pair", "--list", "--json"], ct));
        return [.. doc.RootElement.GetProperty("devices").EnumerateArray().Select(d => new PairedDevice(
            d.GetProperty("id").GetString()!, d.GetProperty("name").GetString() ?? "?",
            d.TryGetProperty("last_seen", out var seen) && seen.TryGetDouble(out var s) ? DateTimeOffset.FromUnixTimeMilliseconds((long)(s * 1000)) : null))];
    }

    /// <summary>이 PC의 서버에서 그 PC의 연결을 끊는다 (서버가 곧바로 그 토큰을 받지 않는다).</summary>
    public static Task RemovePairedAsync(ServerSettings settings, string deviceId, CancellationToken ct = default) =>
        RunServerCommandAsync(settings, ["pair", "--remove", deviceId], ct);

    /// <summary>원격 서버로 띄울 때 처음 쓸 모델 (상태 폴더의 server.json, --model보다 앞선다).</summary>
    public static Task SetSharedModelAsync(ServerSettings settings, string model, CancellationToken ct = default) =>
        RunServerCommandAsync(settings, ["set-model", model], ct);

    private static async Task<string> RunServerCommandAsync(ServerSettings settings, string[] args, CancellationToken ct)
    {
        var exe = FindServerExecutable(settings.Directory) ?? throw new InvalidOperationException(UiText.Current.ServerMissing);
        var info = new System.Diagnostics.ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
        };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(info)!;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var output = p.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = await p.StandardError.ReadToEndAsync(timeout.Token);
        await p.WaitForExitAsync(timeout.Token);
        if (p.ExitCode != 0)
            throw new IOException(string.IsNullOrWhiteSpace(error) ? UiText.Current.CommandFailed(p.ExitCode) : error.Trim());
        return await output;
    }

    [GeneratedRegex(@"^VOXT_UPDATE_REQUESTED name=(.*)$")]
    private static partial Regex UpdateRequestLine();

    [GeneratedRegex(@"^VOXT_LISTENING port=(\d+)\s*$")]
    private static partial Regex ListeningLine();

    [GeneratedRegex(@"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d,\d+ [A-Z]+ voxt: ")]
    private static partial Regex TimestampedLine();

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
