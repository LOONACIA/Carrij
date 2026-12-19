using System.Diagnostics;
using Carrij.Audio;
using Carrij.Client;

namespace Carrij.Mac.Tests;

public sealed class ServerIntegrationTests
{
    private sealed class MacFactAttribute : FactAttribute
    {
        public MacFactAttribute()
        {
            if (!OperatingSystem.IsMacOS()) Skip = "macOS 전용";
        }
    }

    [MacFact]
    public async Task Restart_and_dispose_end_the_whole_server_tree()
    {
        if (!OperatingSystem.IsMacOS()) return;
        var folder = Directory.CreateTempSubdirectory("carrij-server-test-");
        try
        {
            // fake 서버는 자식을 만들지 않는다. SIGTERM을 무시하는 자식을 하나 둔 채 서버로 교체한다.
            string server = Path.Combine(AppContext.BaseDirectory, "server", "carrij-server");
            string wrapper = Path.Combine(folder.FullName, "carrij-server");
            File.CreateSymbolicLink(Path.Combine(folder.FullName, "real-server"), server);
            await File.WriteAllTextAsync(wrapper, """
                #!/bin/sh
                (trap '' TERM; exec /bin/sleep 120) >/dev/null 2>&1 &
                exec ./real-server "$@"
                """);
            File.SetUnixFileMode(wrapper, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            var settings = new ServerSettings { Directory = folder.FullName, Model = "fake", RunLocal = true };
            using var client = new TranscriptionClient();
            using var host = new ServerHost(settings, client, new MacProcessLauncher(),
                new ServerDiscovery(new MacDnsSdBrowser()));

            var first = await RunAsync(host.Start);
            var second = await RunAsync(host.Restart);
            Assert.DoesNotContain(second, first.Contains);
            await AssertExitedAsync(first);
            host.Dispose();
            await AssertExitedAsync(second);

            async Task<IReadOnlyList<int>> RunAsync(Action start)
            {
                var ready = new TaskCompletionSource<ServerStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
                void OnStatus(ServerStatus status)
                {
                    if (status.State is ServerState.Ready or ServerState.Error) ready.TrySetResult(status);
                }
                host.StatusChanged += OnStatus;
                try
                {
                    start();
                    var status = await ready.Task.WaitAsync(TimeSpan.FromSeconds(30));
                    Assert.True(status.State == ServerState.Ready, status.Message);
                }
                finally { host.StatusChanged -= OnStatus; }

                var wav = AudioConvert.ToWav16kMono([.. Enumerable.Range(0, 32000).Select(i => 0.2f * MathF.Sin(i * 0.17f))], 16000);
                var result = await client.TranscribeAsync(host.Endpoint!, wav, "ko", "clean", "e2e",
                    TimeSpan.FromSeconds(10), CancellationToken.None);
                Assert.NotEmpty(result.Text);
                var ids = host.ProcessIds;
                Assert.True(ids.Count >= 3, $"감시 프로그램·서버·자식 PID: {string.Join(",", ids)}");
                return ids;
            }
        }
        finally { folder.Delete(recursive: true); }
    }

    private static async Task AssertExitedAsync(IReadOnlyList<int> ids)
    {
        foreach (int pid in ids)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch (ArgumentException) { } // 이미 종료
        }
    }
}
