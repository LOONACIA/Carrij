using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Carrij.Server.Asr;
using Carrij.Server.Http;
using Carrij.Server.Pairing;

namespace Carrij.Server.Tests;

/// <summary>모델 대신 받은 요청을 적어 두는 엔진.</summary>
internal sealed class RecordingEngine(string status = "ready") : IAsrEngine
{
    public List<(float[] Audio, string Language, string Mode)> Calls { get; } = [];
    public string Status => status;
    public void StartLoading() { }
    public void Dispose() { }

    public Transcription Transcribe(float[] audio, string language, string mode, CancellationToken ct = default)
    {
        Calls.Add((audio, language, mode));
        return new Transcription("테스트 돌려줘", 0.01);
    }

    public EngineHealth Health() => new(status, "fake/model", "cpu", null, null, null);
}

/// <summary>실제 HTTP 서버(Kestrel)를 127.0.0.1의 빈 포트에 띄운다.</summary>
internal sealed class TestServer : IAsyncDisposable
{
    public const string Admin = "admin-token";

    private readonly WebApplication _app;

    private TestServer(WebApplication app, int port, RecordingEngine engine)
    {
        _app = app;
        Engine = engine;
        Http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
    }

    public RecordingEngine Engine { get; }
    public HttpClient Http { get; }

    public static async Task<TestServer> StartAsync(string? token = Admin, StateDir? state = null, long maxBody = ServerApp.DefaultMaxBody,
        RecordingEngine? engine = null, bool hosted = false)
    {
        engine ??= new RecordingEngine();
        var (app, port) = await ServerApp.StartAsync(engine, new HttpOptions("127.0.0.1", 0, token, maxBody, state, state is null ? null : "맥미니",
            Hosted: hosted));
        return new TestServer(app, port, engine);
    }

    public async Task<(int Status, JsonElement Body)> GetAsync(string path, string? token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, path);
        if (token is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await SendAsync(req);
    }

    public async Task<(int Status, JsonElement Body)> PairAsync(string code, string name = "데스크톱", string? previousId = null)
    {
        var body = new Dictionary<string, string> { ["code"] = code, ["device_name"] = name };
        if (previousId is not null) body["previous_device_id"] = previousId;
        using var req = new HttpRequestMessage(HttpMethod.Post, "v1/pair")
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        };
        return await SendAsync(req);
    }

    public async Task<(int Status, JsonElement Body)> TranscribeAsync(byte[] wav, string? token = Admin, params (string Name, string Value)[] fields)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(wav);
        file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        form.Add(file, "file", "audio.wav");
        form.Add(new StringContent("carrij"), "model");
        foreach (var (name, value) in fields) form.Add(new StringContent(value), name);
        using var req = new HttpRequestMessage(HttpMethod.Post, "v1/audio/transcriptions") { Content = form };
        if (token is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await SendAsync(req);
    }

    public async Task<(int Status, JsonElement Body)> SendAsync(HttpRequestMessage req)
    {
        using var resp = await Http.SendAsync(req);
        var text = await resp.Content.ReadAsStringAsync();
        return ((int)resp.StatusCode, text.Length > 0 && text[0] == '{' ? JsonDocument.Parse(text).RootElement.Clone() : default);
    }

    public async ValueTask DisposeAsync()
    {
        Http.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    /// <summary>16kHz가 아닐 수도 있는 PCM16 WAV.</summary>
    public static byte[] Wav(double seconds, int rate = 16_000, int channels = 1)
    {
        int n = (int)(seconds * rate);
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8);
        w.Write(36 + n * 2 * channels);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)channels);
        w.Write(rate);
        w.Write(rate * 2 * channels);
        w.Write((short)(2 * channels));
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(n * 2 * channels);
        for (int i = 0; i < n; i++)
            for (int c = 0; c < channels; c++)
                w.Write((short)(6000 * Math.Sin(2 * Math.PI * 440 * i / rate)));
        return ms.ToArray();
    }
}
