using System.Diagnostics;
using Carrij.Audio;
using Carrij.Platform;
using Carrij.Client;
using Xunit.Abstractions;

namespace Carrij.Tests;

/// <summary>
/// 실제 서버 프로세스를 띄워, 앱이 끝나거나 다시 시작할 때 서버 프로세스 트리가 남지 않는지 본다
/// (남으면 모델이 메모리를 계속 쥐고 있다). 서버는 이 테스트를 빌드할 때 출력 폴더의 server\에 함께 빌드된다.
/// 모델은 CARRIJ_E2E_MODEL, 기본은 곧바로 뜨는 가짜(fake). 실제 모델로: <c>$env:CARRIJ_E2E_MODEL='2.0'; $env:CARRIJ_E2E_WAV='말소리.wav'</c>
/// </summary>
public class ServerIntegrationTests(ITestOutputHelper output)
{
    private static readonly string Model = Environment.GetEnvironmentVariable("CARRIJ_E2E_MODEL") ?? "fake";

    [Fact]
    public async Task Server_starts_transcribes_and_dies_with_its_job()
    {
        var settings = new ServerSettings { Model = Model, RunLocal = true };
        using var client = new TranscriptionClient();
        var host = new ServerHost(settings, client, new JobObjectLauncher(), new ServerDiscovery(new DnsSdBrowser()));
        var sw = Stopwatch.StartNew();
        var status = await StartAsync(host, () => host.Start());
        Assert.True(status.State == ServerState.Ready, status.Message);
        var pids = host.ProcessIds;
        Assert.NotEmpty(pids);
        var endpoint = host.Endpoint!;

        // 실행별 토큰이 없으면 거부
        using (var raw = new HttpClient())
        {
            var r = await raw.GetAsync(new Uri(endpoint.BaseUri, "health"));
            Assert.Equal(System.Net.HttpStatusCode.Unauthorized, r.StatusCode);
        }

        var result = await client.TranscribeAsync(endpoint, await SampleAsync(), "auto", "clean", "e2e",
            TimeSpan.FromSeconds(60), CancellationToken.None);
        Assert.NotEmpty(result.Text);
        output.WriteLine($"{Model}: 준비 {sw.Elapsed.TotalSeconds:0.0}초, 프로세스 {string.Join(",", pids)}, 결과: {result.Text}");

        host.Dispose();
        await AssertAllExitedAsync(pids);
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => client.GetHealthAsync(endpoint, CancellationToken.None));
    }

    /// <summary>모델을 바꿀 때의 경로: Restart → 새 프로세스가 준비되고 옛 프로세스 트리는 종료.</summary>
    [Fact]
    public async Task Restart_replaces_the_process_tree()
    {
        var settings = new ServerSettings { Model = Model, RunLocal = true };
        using var client = new TranscriptionClient();
        using var host = new ServerHost(settings, client, new JobObjectLauncher(), new ServerDiscovery(new DnsSdBrowser()));
        var first = await StartAsync(host, () => host.Start());
        Assert.True(first.State == ServerState.Ready, first.Message);
        var oldPids = host.ProcessIds;

        var second = await StartAsync(host, () => host.Restart());
        Assert.True(second.State == ServerState.Ready, second.Message);
        Assert.DoesNotContain(host.ProcessIds, oldPids.Contains);
        await AssertAllExitedAsync(oldPids);

        var result = await client.TranscribeAsync(host.Endpoint!, await SampleAsync(), "ko", "clean", "e2e-restart",
            TimeSpan.FromSeconds(60), CancellationToken.None);
        Assert.NotEmpty(result.Text);
    }

    /// <summary>
    /// 이 PC도 원격도 고르지 않았으면(처음 실행에 모델이 없을 때) 서버를 띄우지 않는다: 띄우면 묻지 않고 모델 수 GB를 받는다 (설계 §7.2).
    /// "그만 받기"도 같은 길: 돌던 서버 프로세스 트리를 끝낸다.
    /// </summary>
    [Fact]
    public async Task Not_choosing_local_starts_no_server_and_stopping_ends_it()
    {
        var settings = new ServerSettings { Model = Model, RunLocal = false };
        using var client = new TranscriptionClient();
        using var host = new ServerHost(settings, client, new JobObjectLauncher(), new ServerDiscovery(new DnsSdBrowser()));
        var off = await StartAsync(host, () => host.Start());
        Assert.Equal(ServerState.Off, off.State);
        Assert.Empty(host.ProcessIds);
        Assert.Null(host.Endpoint);

        settings.RunLocal = true; // "이 PC에 받기"
        var ready = await StartAsync(host, () => host.Restart());
        Assert.True(ready.State == ServerState.Ready, ready.Message);
        var pids = host.ProcessIds;
        Assert.NotEmpty(pids);

        settings.RunLocal = false; // "그만 받기"
        var stopped = await StartAsync(host, () => host.Restart());
        Assert.Equal(ServerState.Off, stopped.State);
        Assert.Empty(host.ProcessIds);
        await AssertAllExitedAsync(pids);
    }

    private static async Task<ServerStatus> StartAsync(ServerHost host, Action start)
    {
        var ready = new TaskCompletionSource<ServerStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnStatus(ServerStatus s)
        {
            if (s.State is ServerState.Ready or ServerState.Error or ServerState.Off) ready.TrySetResult(s);
        }
        host.StatusChanged += OnStatus;
        try
        {
            start();
            return await ready.Task.WaitAsync(TimeSpan.FromMinutes(5));
        }
        finally
        {
            host.StatusChanged -= OnStatus;
        }
    }

    /// <summary>
    /// 가짜 모델은 2초짜리 소리를 만들어 보낸다. 실제 모델은 말소리가 필요해 CARRIJ_E2E_WAV에 녹음 파일 경로를 준다.
    /// </summary>
    private static async Task<byte[]> SampleAsync()
    {
        if (Model == "fake")
            return AudioConvert.ToWav16kMono([.. Enumerable.Range(0, 32_000).Select(i => 0.2f * MathF.Sin(i * 0.17f))], 16_000);
        var wav = Environment.GetEnvironmentVariable("CARRIJ_E2E_WAV");
        Assert.True(File.Exists(wav), "실제 모델로 돌릴 때는 CARRIJ_E2E_WAV에 말소리 WAV 경로를 준다");
        return await File.ReadAllBytesAsync(wav!);
    }

    private static async Task AssertAllExitedAsync(IReadOnlyCollection<int> pids)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        var alive = pids.Where(IsAlive).ToList();
        while (alive.Count > 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(200);
            alive = alive.Where(IsAlive).ToList();
        }
        Assert.True(alive.Count == 0, $"남아 있는 서버 프로세스: {string.Join(",", alive)}");
    }

    private static bool IsAlive(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
