using System.Net;
using Carrij.Client;

namespace Carrij.Tests;

public class ServerDiscoveryTests
{
    [Fact]
    public void Local_server_matches_any_non_loopback_address_regardless_of_scope()
    {
        IPAddress[] local = [IPAddress.Loopback, IPAddress.IPv6Loopback,
            IPAddress.Parse("192.168.1.8"), IPAddress.Parse("fe80::123%4")];
        Assert.True(ServerDiscovery.IsLocalServer([IPAddress.Parse("10.1.1.1"), IPAddress.Parse("192.168.1.8")], local));
        Assert.True(ServerDiscovery.IsLocalServer([IPAddress.Parse("fe80::123%9")], local));
        Assert.False(ServerDiscovery.IsLocalServer([IPAddress.Loopback, IPAddress.IPv6Loopback, IPAddress.Parse("fe80::124%4")], local));
    }

    [Theory]
    [InlineData("맥미니._carrij._tcp.local", "맥미니")]
    [InlineData("맥미니 (2)._carrij._tcp.local.", "맥미니 (2)")]
    [InlineData(@"my\.mac._carrij._tcp.local", "my.mac")]
    [InlineData(@"a\032b._carrij._tcp.local", "a b")]
    [InlineData("plain", "plain")]
    public void Instance_label_strips_service_and_escapes(string instance, string expected) =>
        Assert.Equal(expected, ServerDiscovery.InstanceLabel(instance));

    [Fact]
    public void Resolved_instance_becomes_server()
    {
        var info = new ServiceInstance("carrij-ab.local", [IPAddress.Parse("100.64.0.1"), IPAddress.Parse("192.168.0.7")], 8765,
            new(StringComparer.OrdinalIgnoreCase) { ["id"] = "ab12", ["model"] = "2.0", ["v"] = "0.1.0" });
        var server = ServerDiscovery.ToServer("맥미니._carrij._tcp.local", info)!;
        Assert.Equal("맥미니", server.Name);
        Assert.Equal("ab12", server.Id);
        Assert.Equal("2.0", server.Model);
        Assert.Equal(new Uri("http://192.168.0.7:8765/"), server.BaseUri);
    }

    [Fact]
    public void Only_a_server_marked_host_app_is_hosted_by_an_app()
    {
        ServiceInstance Info(Dictionary<string, string> txt) => new("h.local", [IPAddress.Parse("192.168.0.20")], 8765,
            new(txt, StringComparer.OrdinalIgnoreCase));
        Assert.True(ServerDiscovery.ToServer("DESKTOP._carrij._tcp.local", Info(new() { ["id"] = "cd", ["host"] = "app" }))!.HostedByApp);
        Assert.False(ServerDiscovery.ToServer("맥미니._carrij._tcp.local", Info(new() { ["id"] = "ab" }))!.HostedByApp); // Mac 서버
    }

    [Fact]
    public void Instance_without_address_is_skipped()
    {
        var info = new ServiceInstance("h", [], 8765, []);
        Assert.Null(ServerDiscovery.ToServer("x._carrij._tcp.local", info));
    }

    [Theory]
    [InlineData("192.168.0.10", "http://192.168.0.10:8765/")]
    [InlineData(" 192.168.0.10:9000 ", "http://192.168.0.10:9000/")]
    [InlineData("http://mac.lan:8765/", "http://mac.lan:8765/")]
    [InlineData("server.local", "http://server.local:8765/")]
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
    [InlineData("192.168.0.10", "100.64.0.5,192.168.0.10")]
    [InlineData("10.0.0.5", "10.0.0.5,172.16.0.1")]
    [InlineData("100.64.0.5", "100.64.0.5")]
    public void Private_lan_address_is_preferred(string expected, string list) =>
        Assert.Equal(IPAddress.Parse(expected), ServerDiscovery.PickAddress([.. list.Split(',').Select(IPAddress.Parse)]));
}
