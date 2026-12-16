using System.Net;
using Voxt.Server;

namespace Voxt.Tests;

public class ServerDiscoveryTests
{
    [Theory]
    [InlineData("맥미니._voxt._tcp.local", "맥미니")]
    [InlineData("맥미니 (2)._voxt._tcp.local.", "맥미니 (2)")]
    [InlineData(@"my\.mac._voxt._tcp.local", "my.mac")]
    [InlineData(@"a\032b._voxt._tcp.local", "a b")]
    [InlineData("plain", "plain")]
    public void Instance_label_strips_service_and_escapes(string instance, string expected) =>
        Assert.Equal(expected, ServerDiscovery.InstanceLabel(instance));

    [Fact]
    public void Resolved_instance_becomes_server()
    {
        var info = new ServerDiscovery.Native.Instance("voxt-ab.local", [IPAddress.Parse("100.64.0.1"), IPAddress.Parse("192.168.0.7")], 8765,
            new(StringComparer.OrdinalIgnoreCase) { ["id"] = "ab12", ["model"] = "2.0", ["v"] = "0.1.0" });
        var server = ServerDiscovery.ToServer("맥미니._voxt._tcp.local", info)!;
        Assert.Equal("맥미니", server.Name);
        Assert.Equal("ab12", server.Id);
        Assert.Equal("2.0", server.Model);
        Assert.Equal(new Uri("http://192.168.0.7:8765/"), server.BaseUri);
    }

    [Fact]
    public void Instance_without_address_is_skipped()
    {
        var info = new ServerDiscovery.Native.Instance("h", [], 8765, []);
        Assert.Null(ServerDiscovery.ToServer("x._voxt._tcp.local", info));
    }

    [Theory]
    [InlineData("192.168.0.10", "http://192.168.0.10:8765/")]
    [InlineData(" 192.168.0.10:9000 ", "http://192.168.0.10:9000/")]
    [InlineData("http://mac.lan:8765/", "http://mac.lan:8765/")]
    [InlineData("my-mac.local", "http://my-mac.local:8765/")]
    public void Address_is_parsed(string text, string expected) =>
        Assert.Equal(new Uri(expected), ServerDiscovery.ParseAddress(text));

    [Theory]
    [InlineData("")]
    [InlineData("192.168.0.10:abc")]
    [InlineData("192.168.0.10:70000")]
    [InlineData("https://x/")]
    [InlineData("a b")]
    [InlineData("host/path")]
    public void Bad_address_is_rejected(string text) => Assert.Null(ServerDiscovery.ParseAddress(text));

    [Fact]
    public void Txt_strings_become_properties()
    {
        var props = ServerDiscovery.ParseTxt(["id=ab", "model=2.0", "flag", "v=a=b"]);
        Assert.Equal("ab", props["ID"]);
        Assert.Equal("", props["flag"]);
        Assert.Equal("a=b", props["v"]);
    }

    [Theory]
    [InlineData("192.168.0.10", "100.64.25.71,192.168.0.10")]
    [InlineData("10.0.0.5", "10.0.0.5,172.16.0.1")]
    [InlineData("100.64.25.71", "100.64.25.71")]
    public void Private_lan_address_is_preferred(string expected, string list) =>
        Assert.Equal(IPAddress.Parse(expected), ServerDiscovery.PickAddress([.. list.Split(',').Select(IPAddress.Parse)]));

    /// <summary>같은 LAN에 광고 중인 서버가 있어야 한다: <c>$env:VOXT_MDNS_TEST='1'; dotnet test --filter ServerDiscoveryTests</c></summary>
    [Fact]
    public async Task Finds_servers_on_lan()
    {
        if (Environment.GetEnvironmentVariable("VOXT_MDNS_TEST") != "1") return;
        ServerDiscovery.Native.Trace = Console.WriteLine;
        var servers = await ServerDiscovery.BrowseAsync(TimeSpan.FromSeconds(4), null, CancellationToken.None);
        foreach (var s in servers) Console.WriteLine($"{s.Name} id={s.Id} {s.BaseUri} model={s.Model} v={s.Version}");
        Assert.NotEmpty(servers);
        var byId = await ServerDiscovery.FindByIdAsync(servers[0].Id!, TimeSpan.FromSeconds(4), CancellationToken.None);
        Assert.Equal(servers[0].BaseUri, byId?.BaseUri);
    }

    /// <summary>
    /// 서버 컴퓨터에서 pair 명령으로 받은 코드로 실제 페어링:
    /// <c>$env:VOXT_PAIR_CODE='123456'; dotnet test --filter Pairs_with_lan_server</c>
    /// </summary>
    [Fact]
    public async Task Pairs_with_lan_server()
    {
        var code = Environment.GetEnvironmentVariable("VOXT_PAIR_CODE");
        if (string.IsNullOrEmpty(code)) return;
        var servers = await ServerDiscovery.BrowseAsync(TimeSpan.FromSeconds(4), null, CancellationToken.None);
        var server = servers.First(s => s.Id is not null && s.Name.Contains(Environment.GetEnvironmentVariable("VOXT_PAIR_NAME") ?? ""));
        using var client = new TranscriptionClient();
        var result = await client.PairAsync(server.BaseUri, code, "voxt-test", CancellationToken.None);
        Assert.Equal(server.Id, result.ServerId);
        var health = await client.GetHealthAsync(new ServerEndpoint(server.BaseUri, result.Token), CancellationToken.None);
        Console.WriteLine($"paired {result.ServerName} {server.BaseUri} status={health.Status} model={health.Model}");
        Assert.Equal(server.Id, health.ServerId);
        var ex = await Assert.ThrowsAsync<ServerRejectedException>(() =>
            client.GetHealthAsync(new ServerEndpoint(server.BaseUri, "wrong"), CancellationToken.None));
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, ex.StatusCode);
    }

    /// <summary>
    /// 페어링한 서버의 주소가 바뀐 경우: 닿지 않는 주소에서 시작해 mDNS로 같은 ID를 찾아 옮기는지.
    /// <c>$env:VOXT_MDNS_TEST='1'; $env:VOXT_PAIR_TOKEN='...'; dotnet test --filter Rediscovers_moved_server</c>
    /// </summary>
    [Fact]
    public async Task Rediscovers_moved_server()
    {
        if (Environment.GetEnvironmentVariable("VOXT_MDNS_TEST") != "1") return;
        var servers = await ServerDiscovery.BrowseAsync(TimeSpan.FromSeconds(4), null, CancellationToken.None);
        var target = servers.First(s => s.Id is not null && s.Name.Contains(Environment.GetEnvironmentVariable("VOXT_PAIR_NAME") ?? ""));
        var settings = new ServerSettings
        {
            Url = $"http://127.0.0.1:{target.Port + 1000}", // 아무도 듣지 않는 주소
            Token = Environment.GetEnvironmentVariable("VOXT_PAIR_TOKEN"),
            Id = target.Id,
            Name = target.Name,
        };
        using var client = new TranscriptionClient();
        using var host = new ServerHost(settings, client);
        var moved = new TaskCompletionSource<string>();
        var ready = new TaskCompletionSource();
        host.ExternalAddressChanged += url => moved.TrySetResult(url);
        host.StatusChanged += s =>
        {
            Console.WriteLine($"{s.State} {s.Message}");
            if (s.State == ServerState.Ready) ready.TrySetResult();
        };
        host.Start();
        var url = await moved.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(target.BaseUri.GetLeftPart(UriPartial.Authority), url);
        if (settings.Token is not null) await ready.Task.WaitAsync(TimeSpan.FromSeconds(15));
    }
}
