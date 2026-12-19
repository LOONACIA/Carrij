namespace Carrij.Server.Tests;

/// <summary>로컬 모드의 실행별 토큰과 요청 크기 제한: 모델에 닿기 전에 막는지 (설계 §6.7).</summary>
public sealed class HttpApiTests
{
    [Fact]
    public async Task Every_endpoint_requires_the_run_token()
    {
        await using var s = await TestServer.StartAsync();
        Assert.Equal(401, (await s.GetAsync("health", null)).Status);
        Assert.Equal(401, (await s.GetAsync("health", "wrong")).Status);
        Assert.Equal(401, (await s.GetAsync("nope", null)).Status);
        var r = await s.TranscribeAsync(TestServer.Wav(1), token: null);
        Assert.Equal("unauthorized", r.Body.GetProperty("error").GetProperty("type").GetString());
        Assert.Empty(s.Engine.Calls);
        Assert.Equal("ready", (await s.GetAsync("health", TestServer.Admin)).Body.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Oversized_or_unsized_bodies_are_rejected_before_parsing()
    {
        await using var s = await TestServer.StartAsync(maxBody: 100_000);
        Assert.Equal(413, (await s.TranscribeAsync(TestServer.Wav(5))).Status); // 약 160KB

        using var chunked = new HttpRequestMessage(HttpMethod.Post, "v1/audio/transcriptions")
        {
            Content = new StreamContent(new MemoryStream("--x\r\n"u8.ToArray())),
        };
        chunked.Headers.Authorization = new("Bearer", TestServer.Admin);
        chunked.Headers.TransferEncodingChunked = true;
        Assert.Equal(411, (await s.SendAsync(chunked)).Status);
        Assert.Empty(s.Engine.Calls);
    }

    [Fact]
    public async Task Requests_that_cannot_be_transcribed_never_reach_the_model()
    {
        await using var s = await TestServer.StartAsync();
        foreach (var field in new[] { ("language", "xx"), ("transcript_mode", "fast"), ("response_format", "srt") })
            Assert.Equal(400, (await s.TranscribeAsync(TestServer.Wav(1), TestServer.Admin, field)).Status);
        Assert.Equal(400, (await s.TranscribeAsync("not a wav file at all"u8.ToArray())).Status);
        var shortAudio = await s.TranscribeAsync(TestServer.Wav(0.05));
        Assert.Equal("", shortAudio.Body.GetProperty("text").GetString());
        Assert.Empty(s.Engine.Calls);

        await using var loading = await TestServer.StartAsync(engine: new RecordingEngine("loading"));
        Assert.Equal(503, (await loading.TranscribeAsync(TestServer.Wav(1))).Status);
    }

    [Fact]
    public async Task Transcription_passes_options_and_16k_mono_audio()
    {
        await using var s = await TestServer.StartAsync();
        var (status, body) = await s.TranscribeAsync(TestServer.Wav(1.5, 48_000, 2), TestServer.Admin, ("language", " KO "), ("transcript_mode", "verbatim"));
        Assert.Equal(200, status);
        Assert.Equal("테스트 돌려줘", body.GetProperty("text").GetString());
        Assert.Equal(1.5, body.GetProperty("duration").GetDouble());
        var (audio, language, mode) = Assert.Single(s.Engine.Calls);
        Assert.Equal(("ko", "verbatim"), (language, mode));
        Assert.InRange(audio.Length, 24_000 - 2, 24_000 + 2);

        await s.TranscribeAsync(TestServer.Wav(1));
        Assert.Equal(("auto", "clean"), (s.Engine.Calls[1].Language, s.Engine.Calls[1].Mode));
    }
}
