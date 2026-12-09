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

    /// <summary>트레이의 모델 전환과 같은 경로: 설정을 바꾸고 Restart → 새 모델로 준비, 옛 프로세스는 종료.</summary>
    [Fact]
    public async Task Model_switch_restarts_with_new_model_and_kills_old_tree()
    {
        if (!Enabled) return;

        var settings = new ServerSettings { Model = "2.0" };
        using var client = new TranscriptionClient();
        using var host = new ServerHost(settings, client);
        var states = new List<ServerStatus>();
        TaskCompletionSource<ServerStatus> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        host.StatusChanged += s =>
        {
            lock (states) states.Add(s);
            if (s.State is ServerState.Ready or ServerState.Error) ready.TrySetResult(s);
        };
        host.Start();
        var first = await ready.Task.WaitAsync(TimeSpan.FromMinutes(5));
        Assert.True(first.State == ServerState.Ready, first.Message);
        Assert.EndsWith("2.0", first.Model);
        var oldPids = host.ProcessIds;

        ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var sw = Stopwatch.StartNew();
        settings.Model = "nano";
        host.Restart();
        var second = await ready.Task.WaitAsync(TimeSpan.FromMinutes(5));
        Assert.True(second.State == ServerState.Ready, second.Message);
        Assert.EndsWith("nano", second.Model);
        output.WriteLine($"전환 {sw.Elapsed.TotalSeconds:0.0}초, {first.Model} → {second.Model} ({second.Device})");

        foreach (var pid in oldPids)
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
            Assert.False(alive, $"옛 서버 PID {pid}가 남아 있음");
        }
        Assert.DoesNotContain(host.ProcessIds, oldPids.Contains);

        var sample = Path.Combine(Path.GetDirectoryName(ServerHost.FindServerDirectory(null))!, "spike", "samples", "short_git.wav");
        var result = await client.TranscribeAsync(host.Endpoint!, await File.ReadAllBytesAsync(sample), "ko", "clean", "e2e-switch",
            TimeSpan.FromSeconds(60), CancellationToken.None);
        output.WriteLine($"nano 결과: {result.Text}");
        Assert.NotEmpty(result.Text);
    }
}