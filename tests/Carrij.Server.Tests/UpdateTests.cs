using System.Formats.Tar;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Carrij.Server.Pairing;
using Carrij.Server.Update;

namespace Carrij.Server.Tests;

/// <summary>원격 서버 업데이트 (설계 §6.7 <c>POST /v1/update</c>): 토큰 없이는 못 하고, 실패하면 설치 폴더를 건드리지 않는다.</summary>
public sealed class UpdateTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("carrij-update-test-").FullName;
    private string Install => Path.Combine(_root, "carrij-server");

    public UpdateTests()
    {
        Directory.CreateDirectory(Install);
        File.WriteAllText(Path.Combine(Install, "carrij-server"), "old");
        File.WriteAllText(Path.Combine(Install, "run-server.sh"), "old");
    }

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public async Task Update_needs_a_token_and_is_refused_where_launchd_cannot_restart_the_server()
    {
        var state = new StateDir(Path.Combine(_root, "state"));
        await using var s = await TestServer.StartAsync(token: null, state: state);
        Assert.Equal(401, (await Post(s, null)).Status);
        Assert.Equal(401, (await Post(s, "wrong")).Status);

        var token = (await s.PairAsync(state.OpenPairing())).Body.GetProperty("token").GetString();
        var (status, body) = await Post(s, token);
        Assert.Equal(501, status); // 시험 서버는 launchd 서비스가 아니다
        Assert.Equal("update_unsupported", body.GetProperty("error").GetProperty("type").GetString());
    }

    [Fact]
    public async Task An_app_hosted_server_only_relays_authorized_requests_to_its_app()
    {
        var state = new StateDir(Path.Combine(_root, "state"));
        await using var s = await TestServer.StartAsync(token: null, state: state, hosted: true);
        Assert.Equal(401, (await Post(s, null)).Status);

        var token = (await s.PairAsync(state.OpenPairing())).Body.GetProperty("token").GetString();
        var (status, body) = await Post(s, token);
        Assert.Equal(202, status);
        Assert.Equal("notified", body.GetProperty("status").GetString());
        Assert.Equal("app", (await s.GetAsync("health", token)).Body.GetProperty("update").GetString());
    }

    [Fact]
    public async Task A_bad_or_not_newer_download_leaves_the_install_untouched()
    {
        var package = Package("new");
        var sha = Sha256(package);
        var badHash = Updater(package, (sha[0] == '0' ? "1" : "0") + sha[1..], latest: "0.2.0"); // 묶음에 시각이 들어가 해시가 매번 다르다
        await Assert.ThrowsAsync<UpdateFailedException>(() => badHash.UpdateAsync("0.1.0", default));
        AssertInstall("old");

        var same = Updater(package, Sha256(package), latest: "0.1.0");
        Assert.IsType<UpdateOutcome.Current>(await same.UpdateAsync("0.1.0+abc123", default)); // 빌드 정보는 보지 않는다
        AssertInstall("old");
    }

    [Fact]
    public async Task A_newer_release_replaces_the_install_and_keeps_the_previous_one()
    {
        var package = Package("new");
        var outcome = await Updater(package, Sha256(package), latest: "0.2.0").UpdateAsync("0.1.0", default);
        Assert.Equal(new UpdateOutcome.Updated("0.1.0", "0.2.0"), outcome);
        AssertInstall("new");
        Assert.Equal("old", File.ReadAllText(Path.Combine(Install + ".old", "carrij-server")));
    }

    private void AssertInstall(string content)
    {
        Assert.Equal(content, File.ReadAllText(Path.Combine(Install, "carrij-server")));
        Assert.False(Directory.Exists(Install + ".new"));
    }

    private ServerUpdater Updater(byte[] package, string sha, string latest) =>
        new(Install, (name, path, _) =>
        {
            File.WriteAllBytes(path, name.EndsWith(".sha256", StringComparison.Ordinal)
                ? System.Text.Encoding.ASCII.GetBytes($"{sha}  {ServerUpdater.Asset}\n")
                : package);
            return Task.CompletedTask;
        }, dir => File.Exists(Path.Combine(dir, "carrij-server")) ? latest : null);

    private static async Task<(int Status, System.Text.Json.JsonElement Body)> Post(TestServer s, string? token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "v1/update") { Content = new ByteArrayContent([]) };
        if (token is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await s.SendAsync(req);
    }

    /// <summary>릴리스의 Mac 서버 묶음처럼: 맨 위에 carrij-server와 run-server.sh.</summary>
    private static byte[] Package(string content)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        using (var tar = new TarWriter(gz, TarEntryFormat.Pax))
        {
            foreach (var name in new[] { "carrij-server", "run-server.sh" })
            {
                tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name)
                {
                    DataStream = new MemoryStream(System.Text.Encoding.ASCII.GetBytes(content)),
                });
            }
        }
        return ms.ToArray();
    }

    private static string Sha256(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
}
