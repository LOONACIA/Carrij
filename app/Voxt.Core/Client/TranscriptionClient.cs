using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;

namespace Voxt.Client;

public sealed record ServerEndpoint(Uri BaseUri, string? Token);

/// <param name="Version">서버 버전 (예: "0.1.0+abc123"). 아주 옛 서버는 보내지 않는다.</param>
/// <param name="Update">이 서버를 어떻게 업데이트하는지: self(Mac 서비스), app(앱이 공유하는 서버), manual. 옛 서버는 보내지 않는다.</param>
public sealed record ServerHealth(string Status, string? Model, string? Device, string? Error,
    string? ServerId = null, string? ServerName = null, DownloadProgress? Download = null, string? Version = null,
    string? Update = null);

/// <summary>원격 서버 업데이트를 부탁한 결과 (설계 §6.7 <c>POST /v1/update</c>).</summary>
public enum ServerUpdateResult
{
    /// <summary>새 버전으로 바꿨다. 서버가 다시 시작하는 중이다.</summary>
    Updating,
    /// <summary>최신 릴리스가 서버보다 새것이 아니다.</summary>
    Current,
    /// <summary>옛 서버(404)라 앱에서 업데이트할 수 없다: Mac에서 설치 명령으로.</summary>
    NeedsCommand,
    /// <summary>손으로 띄운 서버(501): 서버 컴퓨터에서 업데이트해야 한다.</summary>
    Manual,
    /// <summary>앱이 공유하는 서버: 그 PC의 앱에 알렸다. 업데이트는 그 PC에서 누를 때.</summary>
    Notified,
}

/// <summary>서버가 첫 실행에 모델 파일을 받는 중일 때 (바이트). 옛 서버는 보내지 않는다.</summary>
public sealed record DownloadProgress(long Done, long Total);

/// <summary>페어링 결과: 이 기기 전용 토큰과 서버 신원.</summary>
public sealed record PairResult(string Token, string? ServerId, string? ServerName, string? DeviceId = null);

/// <summary>서버가 요청을 거절했을 때 (401 토큰, 403 페어링 코드 등). 알려진 오류 유형은 앱 언어로 표시한다.</summary>
public sealed class ServerRejectedException(string message, HttpStatusCode status, string? type)
    : HttpRequestException(message, null, status)
{
    public string? Type { get; } = type;
}

public sealed record InstalledModel(string Model, long Bytes);

/// <param name="Current">지금 쓰는 모델 (이 PC면 설정의 모델).</param>
public sealed record InstalledModels(string? Current, IReadOnlyList<InstalledModel> Models);

public sealed record TranscriptionResult(string Text, double DurationSeconds, string Language, int ProcessingMs);

public sealed class TranscriptionException(string message, bool timedOut = false, Exception? inner = null, bool unauthorized = false)
    : Exception(message, inner)
{
    public bool TimedOut { get; } = timedOut;
    /// <summary>서버가 토큰을 받지 않았다 (401). 다시 말해도 안 되고 다시 페어링해야 한다.</summary>
    public bool Unauthorized { get; } = unauthorized;
}

/// <summary>voxt 서버(OpenAI 호환 API) 클라이언트.</summary>
public sealed class TranscriptionClient : IDisposable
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

    private Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        request.Headers.AcceptLanguage.ParseAdd(UiText.Current.LanguageCode);
        return _http.SendAsync(request, ct);
    }

    public async Task<ServerHealth> GetHealthAsync(ServerEndpoint endpoint, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(5));
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint.BaseUri, "health"));
        Authorize(request, endpoint);
        using var response = await SendAsync(request, cts.Token);
        var body = await response.Content.ReadAsStringAsync(cts.Token);
        if (!response.IsSuccessStatusCode) throw Rejected(response.StatusCode, body);
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        return new ServerHealth(Str(root, "status") ?? "unknown", Str(root, "model"), Str(root, "device"), Str(root, "error"),
            Str(root, "server_id"), Str(root, "server_name"),
            root.TryGetProperty("download", out var dl) && dl.ValueKind == JsonValueKind.Object
                && dl.TryGetProperty("done", out var done) && done.TryGetInt64(out var dv)
                && dl.TryGetProperty("total", out var total) && total.TryGetInt64(out var tv)
                ? new DownloadProgress(dv, tv) : null,
            Str(root, "version"), Str(root, "update"));
    }

    /// <summary>
    /// 원격 서버가 스스로 최신 릴리스로 업데이트하게 한다. 서버가 받고 풀 때까지 응답을 붙잡으므로 넉넉히 기다린다.
    /// 받아쓰는 중(409)·받기 실패(502)는 서버가 보낸 문구로 <see cref="ServerRejectedException"/>.
    /// </summary>
    public async Task<ServerUpdateResult> UpdateServerAsync(ServerEndpoint endpoint, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint.BaseUri, "v1/update"))
        {
            Content = new ByteArrayContent([]), // 서버는 POST에 Content-Length를 요구한다
        };
        Authorize(request, endpoint);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromMinutes(10));
        using var response = await SendAsync(request, cts.Token);
        var text = await response.Content.ReadAsStringAsync(cts.Token);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed) return ServerUpdateResult.NeedsCommand;
        if (response.StatusCode == HttpStatusCode.NotImplemented) return ServerUpdateResult.Manual;
        if (!response.IsSuccessStatusCode) throw Rejected(response.StatusCode, text);
        if (response.StatusCode != HttpStatusCode.Accepted) return ServerUpdateResult.Current;
        using var doc = JsonDocument.Parse(text);
        return Str(doc.RootElement, "status") == "notified" ? ServerUpdateResult.Notified : ServerUpdateResult.Updating;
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
        using var response = await SendAsync(request, cts.Token);
        var text = await response.Content.ReadAsStringAsync(cts.Token);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new ServerRejectedException(UiText.Current.PairUnsupported,
                response.StatusCode, "not_found");
        if (!response.IsSuccessStatusCode) throw Rejected(response.StatusCode, text);
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        var token = Str(root, "token");
        if (string.IsNullOrEmpty(token)) throw new JsonException("token 없음");
        return new PairResult(token, Str(root, "server_id"), Str(root, "server_name"), Str(root, "device_id"));
    }

    // ---- 원격 서버의 모델 (설계 §6.7). 옛 서버에는 없어 404: 앱은 "서버 업데이트 필요"로 본다 ----

    /// <summary>원격 서버가 쓸 모델을 바꾼다. 서버는 그 모델을 받아(없으면) 다시 불러온다. 그 서버를 쓰는 모든 PC에 적용된다.</summary>
    public async Task SetModelAsync(ServerEndpoint endpoint, string model, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint.BaseUri, "v1/model"))
        {
            Content = JsonContent(new Dictionary<string, string> { ["model"] = model }),
        };
        await SendModelRequestAsync(request, endpoint, ct);
    }

    /// <summary>원격 서버가 받아 둔 모델과 크기, 지금 쓰는 모델.</summary>
    public async Task<InstalledModels> ListModelsAsync(ServerEndpoint endpoint, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint.BaseUri, "v1/models"));
        using var doc = JsonDocument.Parse(await SendModelRequestAsync(request, endpoint, ct));
        var root = doc.RootElement;
        var current = Str(root, "current");
        return new InstalledModels(current, [.. root.GetProperty("models").EnumerateArray()
            .Select(m => new InstalledModel(Str(m, "model") ?? "?", m.GetProperty("bytes").GetInt64()))]);
    }

    /// <summary>원격 서버의 받은 모델을 지운다 (지금 쓰는 모델은 서버가 409로 거부).</summary>
    public async Task DeleteModelAsync(ServerEndpoint endpoint, string model, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, new Uri(endpoint.BaseUri, $"v1/models/{Uri.EscapeDataString(model)}"));
        await SendModelRequestAsync(request, endpoint, ct);
    }

    /// <summary>
    /// 원격 서버에서 이 PC의 페어링을 지운다 (<c>DELETE /v1/pair</c>, 이 PC의 토큰으로 자기 자신만).
    /// true: 서버에서 지웠거나 이미 해제돼 있었다(401). false: 옛 서버라 지울 수 없다(404, Mac에서 pair --remove).
    /// </summary>
    public async Task<bool> UnpairAsync(ServerEndpoint endpoint, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, new Uri(endpoint.BaseUri, "v1/pair"));
        Authorize(request, endpoint);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(5));
        using var response = await SendAsync(request, cts.Token);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed) return false;
        if (response.StatusCode == HttpStatusCode.Unauthorized) return true;
        if (!response.IsSuccessStatusCode) throw Rejected(response.StatusCode, await response.Content.ReadAsStringAsync(cts.Token));
        return true;
    }

    private async Task<string> SendModelRequestAsync(HttpRequestMessage request, ServerEndpoint endpoint, CancellationToken ct)
    {
        Authorize(request, endpoint);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(15)); // 지우기는 몇 GB를 지우므로 조금 넉넉히
        using var response = await SendAsync(request, cts.Token);
        var text = await response.Content.ReadAsStringAsync(cts.Token);
        // 새 서버는 이 경로들에서 404를 내지 않는다 (없는 모델을 지우면 200 deleted=false)
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new ServerRejectedException(UiText.Current.OldModelServer, response.StatusCode, "server_outdated");
        if (!response.IsSuccessStatusCode) throw Rejected(response.StatusCode, text);
        return text;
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
            using var response = await SendAsync(request, cts.Token);
            var body = await response.Content.ReadAsStringAsync(cts.Token);
            if (!response.IsSuccessStatusCode)
                throw new TranscriptionException(Rejected(response.StatusCode, body).Message, unauthorized: response.StatusCode == HttpStatusCode.Unauthorized);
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
            throw new TranscriptionException(UiText.Current.Timeout(timeout.TotalSeconds), timedOut: true, ex);
        }
        catch (HttpRequestException ex)
        {
            throw new TranscriptionException(UiText.Current.CannotConnect(DescribeError(ex)), inner: ex);
        }
        catch (JsonException ex)
        {
            throw new TranscriptionException(UiText.Current.InvalidResponse, inner: ex);
        }
    }

    /// <summary>
    /// 연결 실패를 사용자에게 보여 줄 문구로 바꾼다. .NET 예외 문구("A task was canceled." 등)는 영어이고
    /// 원인을 알기 어려워서, 흔한 경우는 원인을 짐작할 수 있게 적는다.
    /// </summary>
    public static string DescribeError(Exception ex)
    {
        if (ex is OperationCanceledException or TimeoutException)
            return UiText.Current.NoResponse;
        if (ex is JsonException) return UiText.Current.InvalidResponse;
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is SocketException se)
            {
                return se.SocketErrorCode switch
                {
                    SocketError.ConnectionRefused => UiText.Current.Refused,
                    SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain => UiText.Current.HostMissing,
                    SocketError.NetworkUnreachable or SocketError.HostUnreachable or SocketError.NetworkDown
                        => UiText.Current.Unreachable,
                    SocketError.TimedOut => UiText.Current.NoResponse,
                    SocketError.ConnectionReset or SocketError.ConnectionAborted => UiText.Current.Reset,
                    _ => UiText.Current.NetworkError(se.SocketErrorCode.ToString()),
                };
            }
        }
        if (ex is HttpRequestException { HttpRequestError: HttpRequestError.ResponseEnded or HttpRequestError.InvalidResponse })
            return UiText.Current.ResponseEnded;
        return ex.Message;
    }

    private static void Authorize(HttpRequestMessage request, ServerEndpoint endpoint)
    {
        if (!string.IsNullOrEmpty(endpoint.Token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", endpoint.Token);
    }

    private static ServerRejectedException Rejected(HttpStatusCode status, string body)
    {
        string? type = null;
        string? message = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("error", out var err)
                && err.ValueKind == JsonValueKind.Object)
            {
                type = Str(err, "type");
                message = Str(err, "message");
            }
        }
        catch (JsonException)
        {
        }
        var text = UiText.Current.ServerMessage(type, message);
        return new ServerRejectedException(text is null ? UiText.Current.HttpError((int)status) : $"{text} ({(int)status})", status, type);
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public void Dispose() => _http.Dispose();
}
