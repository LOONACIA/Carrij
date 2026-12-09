using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Voxt.Server;

internal sealed record ServerEndpoint(Uri BaseUri, string? Token);

internal sealed record ServerHealth(string Status, string? Model, string? Device, string? Error);

internal sealed record TranscriptionResult(string Text, double DurationSeconds, string Language, int ProcessingMs);

internal sealed class TranscriptionException(string message, bool timedOut = false, Exception? inner = null)
    : Exception(message, inner)
{
    public bool TimedOut { get; } = timedOut;
}

/// <summary>voxt 서버(OpenAI 호환 API) 클라이언트.</summary>
internal sealed class TranscriptionClient : IDisposable
{
    private readonly HttpClient _http = new(new SocketsHttpHandler
    {
        UseProxy = false, // 127.0.0.1에 시스템 프록시를 쓰지 않는다
        ConnectTimeout = TimeSpan.FromSeconds(5),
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
        if (!response.IsSuccessStatusCode) throw new HttpRequestException(ErrorMessage(response.StatusCode, body));
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        return new ServerHealth(Str(root, "status") ?? "unknown", Str(root, "model"), Str(root, "device"), Str(root, "error"));
    }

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
            if (!response.IsSuccessStatusCode) throw new TranscriptionException(ErrorMessage(response.StatusCode, body));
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
            throw new TranscriptionException($"변환 시간이 초과됐습니다 ({timeout.TotalSeconds:0}초).", timedOut: true, ex);
        }
        catch (HttpRequestException ex)
        {
            throw new TranscriptionException($"서버에 연결할 수 없습니다: {ex.Message}", inner: ex);
        }
        catch (JsonException ex)
        {
            throw new TranscriptionException("서버 응답 형식이 잘못됐습니다.", inner: ex);
        }
    }

    private static void Authorize(HttpRequestMessage request, ServerEndpoint endpoint)
    {
        if (!string.IsNullOrEmpty(endpoint.Token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", endpoint.Token);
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
