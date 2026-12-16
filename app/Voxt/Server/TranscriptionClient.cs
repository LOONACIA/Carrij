using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;

namespace Voxt.Server;

internal sealed record ServerEndpoint(Uri BaseUri, string? Token);

internal sealed record ServerHealth(string Status, string? Model, string? Device, string? Error,
    string? ServerId = null, string? ServerName = null, DownloadProgress? Download = null);

/// <summary>서버가 첫 실행에 모델 파일을 받는 중일 때 (바이트). 옛 서버는 보내지 않는다.</summary>
internal sealed record DownloadProgress(long Done, long Total);

/// <summary>페어링 결과: 이 기기 전용 토큰과 서버 신원.</summary>
internal sealed record PairResult(string Token, string? ServerId, string? ServerName, string? DeviceId = null);

/// <summary>서버가 요청을 거절했을 때 (401 토큰, 403 페어링 코드 등). 메시지는 서버가 보낸 한국어 문구.</summary>
internal sealed class ServerRejectedException(string message, HttpStatusCode status, string? type)
    : HttpRequestException(message, null, status)
{
    public string? Type { get; } = type;
}

internal sealed record TranscriptionResult(string Text, double DurationSeconds, string Language, int ProcessingMs);

internal sealed class TranscriptionException(string message, bool timedOut = false, Exception? inner = null, bool unauthorized = false)
    : Exception(message, inner)
{
    public bool TimedOut { get; } = timedOut;
    /// <summary>서버가 토큰을 받지 않았다 (401). 다시 말해도 안 되고 다시 페어링해야 한다.</summary>
    public bool Unauthorized { get; } = unauthorized;
}

/// <summary>voxt 서버(OpenAI 호환 API) 클라이언트.</summary>
internal sealed class TranscriptionClient : IDisposable
{
    private readonly HttpClient _http = new(new SocketsHttpHandler
    {
        UseProxy = false, // 127.0.0.1에 시스템 프록시를 쓰지 않는다
        ConnectTimeout = TimeSpan.FromSeconds(5),
        // 서버가 닫은 연결을 다시 쓰면 요청이 실패한다 (변환 요청은 POST라 자동 재시도도 없음).
        // 서버가 쉬는 연결을 닫는 시간보다 짧게 잡아, 그 전에 이쪽에서 먼저 버린다.
        // voxt 서버는 30초지만, 쉬는 연결을 몇 초 만에 닫는 다른 OpenAI 호환 서버도 있어 짧게 둔다.
        PooledConnectionIdleTimeout = TimeSpan.FromSeconds(2),
    })
    {
        Timeout = Timeout.InfiniteTimeSpan, // 요청마다 CancellationToken으로 제한
    };

    public async Task<ServerHealth> GetHealthAsync(ServerEndpoint endpoint, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(5));
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint.BaseUri, "health"));
        Authorize(request, endpoint);
        using var response = await _http.SendAsync(request, cts.Token);
        var body = await response.Content.ReadAsStringAsync(cts.Token);
        if (!response.IsSuccessStatusCode) throw Rejected(response.StatusCode, body);
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        return new ServerHealth(Str(root, "status") ?? "unknown", Str(root, "model"), Str(root, "device"), Str(root, "error"),
            Str(root, "server_id"), Str(root, "server_name"),
            root.TryGetProperty("download", out var dl) && dl.ValueKind == JsonValueKind.Object
                && dl.TryGetProperty("done", out var done) && done.TryGetInt64(out var dv)
                && dl.TryGetProperty("total", out var total) && total.TryGetInt64(out var tv)
                ? new DownloadProgress(dv, tv) : null);
    }

    /// <summary>원격 서버에 페어링 코드를 보내 이 기기 전용 토큰을 받는다 (설계 §6.7).</summary>
    /// <param name="previousDeviceId">이 기기가 전에 받은 ID. 서버는 그 항목을 새 토큰으로 바꾼다 (옛 서버는 무시).</param>
    public async Task<PairResult> PairAsync(Uri baseUri, string code, string deviceName, string? previousDeviceId,
        CancellationToken ct)
    {
        var body = new Dictionary<string, string> { ["code"] = code, ["device_name"] = deviceName };
        if (!string.IsNullOrEmpty(previousDeviceId)) body["previous_device_id"] = previousDeviceId;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(10));
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUri, "v1/pair"))
        {
            Content = JsonContent(body),
        };
        using var response = await _http.SendAsync(request, cts.Token);
        var text = await response.Content.ReadAsStringAsync(cts.Token);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new ServerRejectedException("이 서버는 페어링을 지원하지 않습니다. 서버를 --remote로 실행했는지 확인하세요.",
                response.StatusCode, "not_found");
        if (!response.IsSuccessStatusCode) throw Rejected(response.StatusCode, text);
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        var token = Str(root, "token");
        if (string.IsNullOrEmpty(token)) throw new JsonException("token 없음");
        return new PairResult(token, Str(root, "server_id"), Str(root, "server_name"), Str(root, "device_id"));
    }

    private static StringContent JsonContent(object value) =>
        new(JsonSerializer.Serialize(value), System.Text.Encoding.UTF8, "application/json");

    public async Task<TranscriptionResult> TranscribeAsync(ServerEndpoint endpoint, byte[] wav, string language,
        string transcriptMode, string requestId, TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(wav);
        file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        form.Add(file, "file", "audio.wav");
        form.Add(new StringContent("voxt"), "model");
        form.Add(new StringContent(language), "language");
        form.Add(new StringContent(transcriptMode), "transcript_mode");
        form.Add(new StringContent("json"), "response_format");

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint.BaseUri, "v1/audio/transcriptions"))
        {
            Content = form,
        };
        Authorize(request, endpoint);
        request.Headers.Add("X-Request-Id", requestId);
        try
        {
            using var response = await _http.SendAsync(request, cts.Token);
            var body = await response.Content.ReadAsStringAsync(cts.Token);
            if (!response.IsSuccessStatusCode)
                throw new TranscriptionException(ErrorMessage(response.StatusCode, body), unauthorized: response.StatusCode == HttpStatusCode.Unauthorized);
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            return new TranscriptionResult(
                Str(root, "text") ?? "",
                root.TryGetProperty("duration", out var d) && d.TryGetDouble(out var dv) ? dv : 0,
                Str(root, "language") ?? language,
                root.TryGetProperty("processing_ms", out var p) && p.TryGetInt32(out var pv) ? pv : 0);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new TranscriptionException($"받아쓰기 시간이 초과됐습니다 ({timeout.TotalSeconds:0}초).", timedOut: true, ex);
        }
        catch (HttpRequestException ex)
        {
            throw new TranscriptionException($"서버에 연결할 수 없습니다: {DescribeError(ex)}", inner: ex);
        }
        catch (JsonException ex)
        {
            throw new TranscriptionException("서버 응답 형식이 잘못됐습니다.", inner: ex);
        }
    }

    /// <summary>
    /// 연결 실패를 사용자에게 보여 줄 문구로 바꾼다. .NET 예외 문구("A task was canceled." 등)는 영어이고
    /// 원인을 알기 어려워서, 흔한 경우는 원인을 짐작할 수 있게 적는다.
    /// </summary>
    internal static string DescribeError(Exception ex)
    {
        if (ex is OperationCanceledException or TimeoutException)
            return "응답이 없습니다 (시간 초과). 서버가 꺼져 있거나 네트워크가 끊겼을 수 있습니다.";
        if (ex is JsonException) return "서버 응답 형식이 잘못됐습니다.";
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is SocketException se)
            {
                return se.SocketErrorCode switch
                {
                    SocketError.ConnectionRefused => "서버가 꺼져 있거나 포트가 닫혀 있습니다 (연결 거부).",
                    SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain => "서버 주소를 찾을 수 없습니다.",
                    SocketError.NetworkUnreachable or SocketError.HostUnreachable or SocketError.NetworkDown
                        => "서버까지 가는 네트워크가 없습니다.",
                    SocketError.TimedOut => "응답이 없습니다 (시간 초과). 서버가 꺼져 있거나 네트워크가 끊겼을 수 있습니다.",
                    SocketError.ConnectionReset or SocketError.ConnectionAborted => "서버가 연결을 끊었습니다.",
                    _ => $"네트워크 오류 ({se.SocketErrorCode}).",
                };
            }
        }
        if (ex is HttpRequestException { HttpRequestError: HttpRequestError.ResponseEnded or HttpRequestError.InvalidResponse })
            return "서버가 응답 도중 연결을 끊었습니다.";
        return ex.Message; // 서버가 보낸 오류(401 토큰 등)는 이미 한국어 문구
    }

    private static void Authorize(HttpRequestMessage request, ServerEndpoint endpoint)
    {
        if (!string.IsNullOrEmpty(endpoint.Token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", endpoint.Token);
    }

    private static ServerRejectedException Rejected(HttpStatusCode status, string body)
    {
        string? type = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var err)) type = Str(err, "type");
        }
        catch (JsonException)
        {
        }
        return new ServerRejectedException(ErrorMessage(status, body), status, type);
    }

    private static string ErrorMessage(HttpStatusCode status, string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var err) && Str(err, "message") is { } message)
                return $"{message} ({(int)status})";
        }
        catch (JsonException)
        {
        }
        return $"서버 오류 ({(int)status})";
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public void Dispose() => _http.Dispose();
}
