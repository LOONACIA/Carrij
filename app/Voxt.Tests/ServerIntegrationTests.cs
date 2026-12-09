using System.Diagnostics;
using Voxt.Server;
using Xunit.Abstractions;

namespace Voxt.Tests;

/// <summary>
/// 실제 모델로 서버를 띄우는 통합 테스트. 오래 걸리므로 VOXT_E2E=1일 때만 실행한다.
/// 모델: VOXT_E2E_MODEL (기본 2.0)
/// </summary>
public class ServerIntegrationTests(ITestOutputHelper output)
{
    private static readonly bool Enabled = Environment.GetEnvironmentVariable("VOXT_E2E") == "1";

    [Fact]
    public async Task Server_starts_transcribes_and_dies_with_its_job()
    {
        if (!Enabled) return;

        var serverDir = ServerHost.FindServerDirectory(null);
        Assert.NotNull(serverDir);
        var sample = Path.Combine(Path.GetDirectoryName(serverDir)!, "spike", "samples", "negation.wav");
        Assert.True(File.Exists(sample), sample);

        var settings = new ServerSettings { Model = Environment.GetEnvironmentVariable("VOXT_E2E_MODEL") ?? "2.0" };
        using var client = new TranscriptionClient();
        var host = new ServerHost(settings, client);
        var ready = new TaskCompletionSource<ServerStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.StatusChanged += s =>
        {
            if (s.State is ServerState.Ready or ServerState.Error) ready.TrySetResult(s);
        };
        var sw = Stopwatch.StartNew();
        host.Start();
        var status = await ready.Task.WaitAsync(TimeSpan.FromMinutes(5));
        Assert.True(status.State == ServerState.Ready, status.Message);
        var startup = sw.Elapsed;

        var pids = host.ProcessIds;
        Assert.NotEmpty(pids);
        var endpoint = host.Endpoint!;

        // 토큰이 없으면 거부
        using (var raw = new HttpClient())
        {
            var r = await raw.GetAsync(new Uri(endpoint.BaseUri, "health"));
            Assert.Equal(System.Net.HttpStatusCode.Unauthorized, r.StatusCode);
        }

        var wav = await File.ReadAllBytesAsync(sample);
        var result = await client.TranscribeAsync(endpoint, wav, "auto", "clean", "e2e", TimeSpan.FromSeconds(60), CancellationToken.None);
        Assert.Contains("하지 마", result.Text);
        output.WriteLine($"시작 {startup.TotalSeconds:0.0}초, 프로세스 {string.Join(",", pids)}, 결과: {result.Text} ({result.ProcessingMs}ms)");

        host.Dispose();
        await Task.Delay(3000);
        foreach (var pid in pids)
        {
            bool alive;
            try
            {
                using var p = Process.GetProcessById(pid);
                alive = !p.HasExited;
            }
            catch (ArgumentException)
            {
                alive = false;
            }
            Assert.False(alive, $"PID {pid}가 남아 있음");
        }
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => client.GetHealthAsync(endpoint, CancellationToken.None));
    }
}
