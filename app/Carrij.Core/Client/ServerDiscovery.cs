using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Carrij.Client;

/// <summary>mDNS로 찾은 Carrij 원격 서버.</summary>
public sealed record DiscoveredServer(string Instance, string Name, string? Id, IPAddress Address, int Port,
    string? Model, string? Version)
{
    public bool IsLocal { get; init; }

    /// <summary>Carrij 앱이 공유하는 서버 (TXT <c>host=app</c>, 설계 §6.7). 페어링 코드는 그 PC의 설정 창에 보인다.</summary>
    public bool HostedByApp { get; init; }

    public Uri BaseUri => new($"http://{Address}:{Port}/");
}

/// <summary>
/// 같은 LAN의 Carrij 원격 서버(<c>_carrij._tcp.local</c>)를 찾는다 (설계 §6.7).
/// </summary>
public sealed class ServerDiscovery(IServerBrowser browser)
{
    internal Func<IPAddress[]> LocalAddresses { get; init; } = ReadLocalAddresses;

    private static IPAddress[] ReadLocalAddresses()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Select(a => a.Address).ToArray();
        }
        catch (NetworkInformationException)
        {
            return []; // 안내를 못 해도 원격 서버 찾기는 계속한다
        }
    }

    internal static bool IsLocalServer(IReadOnlyList<IPAddress> advertised, IReadOnlyList<IPAddress> local) =>
        advertised.Any(a => !IPAddress.IsLoopback(a) &&
            local.Any(b => a.GetAddressBytes().AsSpan().SequenceEqual(b.GetAddressBytes())));

    public const string ServiceType = "_carrij._tcp.local";

    /// <summary>원격 서버(<c>--remote</c>)의 기본 포트.</summary>
    public const int DefaultPort = 8765;

    /// <summary>
    /// 사용자가 적은 서버 주소를 기본 URI로. "192.168.0.10", "mac.lan:9000", "http://192.168.0.10:8765/"를 받는다.
    /// 포트가 없으면 <see cref="DefaultPort"/>. 형식이 틀리면 null.
    /// </summary>
    public static Uri? ParseAddress(string? text)
    {
        var s = (text ?? "").Trim();
        if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) s = s[7..];
        s = s.TrimEnd('/');
        if (s.Length == 0 || s.Contains('/') || s.Contains("://", StringComparison.Ordinal)) return null;
        string host = s;
        int port = DefaultPort;
        int colon = s.LastIndexOf(':');
        if (colon >= 0 && !s.EndsWith(']'))
        {
            if (!int.TryParse(s.AsSpan(colon + 1), out port) || port is < 1 or > 65535) return null;
            host = s[..colon];
        }
        if (Uri.CheckHostName(host.Trim('[', ']')) == UriHostNameType.Unknown) return null;
        return Uri.TryCreate($"http://{host}:{port}/", UriKind.Absolute, out var uri) ? uri : null;
    }

    /// <summary><paramref name="duration"/> 동안 찾고, 새로 찾거나 주소가 바뀔 때마다 <paramref name="found"/>를 부른다 (스레드 풀에서).</summary>
    public async Task<IReadOnlyList<DiscoveredServer>> BrowseAsync(TimeSpan duration, Action<DiscoveredServer>? found,
        CancellationToken ct)
    {
        var local = new Lazy<IPAddress[]>(LocalAddresses);
        var results = new ConcurrentDictionary<string, DiscoveredServer>(StringComparer.OrdinalIgnoreCase);
        var resolving = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        var pending = new List<Task>();
        var gate = new Lock();

        void Add(DiscoveredServer server)
        {
            bool changed = true;
            results.AddOrUpdate(server.Instance, server, (_, old) =>
            {
                changed = old != server;
                return server;
            });
            if (changed) found?.Invoke(server);
        }

        void OnInstance(string instance, ServiceInstance? info)
        {
            if (info is not null && ToServer(instance, info, local.Value) is { } server)
            {
                Add(server);
                return;
            }
            if (results.ContainsKey(instance) || !resolving.TryAdd(instance, 0)) return;
            var task = ResolveAsync(instance, TimeSpan.FromSeconds(3), ct).ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully && t.Result is { } resolved) Add(resolved);
                resolving.TryRemove(instance, out _);
            }, TaskScheduler.Default);
            lock (gate) pending.Add(task);
        }

        using (browser.Browse(ServiceType, OnInstance))
        {
            try
            {
                await Task.Delay(duration, ct);
            }
            catch (OperationCanceledException)
            {
            }
        }
        Task[] waits;
        lock (gate) waits = [.. pending];
        try
        {
            await Task.WhenAll(waits).WaitAsync(TimeSpan.FromSeconds(3));
        }
        catch (Exception)
        {
        }
        return [.. results.Values.OrderBy(s => s.Name, StringComparer.CurrentCulture)];
    }

    /// <summary>이 컴퓨터에서 도는(LAN에 알린) Carrij 서버를 찾는다. 찾으면 바로 끝낸다.</summary>
    public async Task<DiscoveredServer?> FindLocalAsync(TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        DiscoveredServer? hit = null;
        await BrowseAsync(timeout, server =>
        {
            if (!server.IsLocal) return;
            hit ??= server;
            cts.Cancel();
        }, cts.Token);
        return hit;
    }

    /// <summary>
    /// 이 컴퓨터의 기본 포트(127.0.0.1:8765)에 원격용 Carrij 서버가 떠 있는지. 같은 컴퓨터 안의 통신이라 macOS 로컬 네트워크 권한과
    /// 관계없다 (처음 실행에 허용 창이 떠 있는 동안 mDNS로는 아무것도 보이지 않는다). 토큰 없이 /health를 물으면 Carrij 서버는
    /// Carrij 오류 형식의 401로, 토큰을 안 받는 서버는 server_id가 든 200으로 답한다. 이 앱이 띄우는 서버는 다른 포트를 쓴다.
    /// </summary>
    public static async Task<bool> IsServerOnLoopbackAsync(TimeSpan timeout, CancellationToken ct)
    {
        try
        {
            using var http = new HttpClient { Timeout = timeout };
            http.DefaultRequestHeaders.AcceptLanguage.ParseAdd(UiText.Current.LanguageCode);
            using var response = await http.GetAsync($"http://127.0.0.1:{DefaultPort}/health", ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            return response.StatusCode == HttpStatusCode.Unauthorized
                ? body.Contains("\"unauthorized\"", StringComparison.Ordinal)
                : response.IsSuccessStatusCode && body.Contains("\"server_id\"", StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>서버 ID로 찾는다. 찾으면 바로 끝낸다.</summary>
    public async Task<DiscoveredServer?> FindByIdAsync(string id, TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        DiscoveredServer? match = null;
        await BrowseAsync(timeout, server =>
        {
            if (string.Equals(server.Id, id, StringComparison.OrdinalIgnoreCase))
            {
                match = server;
                cts.Cancel();
            }
        }, cts.Token);
        ct.ThrowIfCancellationRequested();
        return match;
    }

    public async Task<DiscoveredServer?> ResolveAsync(string instance, TimeSpan timeout, CancellationToken ct)
    {
        var info = await browser.ResolveAsync(instance, timeout, ct);
        return info is null ? null : ToServer(instance, info, LocalAddresses());
    }

    internal static DiscoveredServer? ToServer(string instance, ServiceInstance info, IPAddress[]? local = null)
    {
        var address = PickAddress(info.Addresses);
        if (address is null || info.Port == 0) return null;
        info.Properties.TryGetValue("id", out var id);
        info.Properties.TryGetValue("model", out var model);
        info.Properties.TryGetValue("v", out var version);
        info.Properties.TryGetValue("host", out var host);
        return new DiscoveredServer(instance, InstanceLabel(instance), NullIfEmpty(id), address, info.Port,
            NullIfEmpty(model), NullIfEmpty(version))
        {
            IsLocal = IsLocalServer(info.Addresses, local ?? []),
            HostedByApp = string.Equals(host, "app", StringComparison.Ordinal),
        };
    }

    /// <summary>
    /// 주소가 여러 개면 사설 LAN 주소(10/8, 172.16/12, 192.168/16)를 고른다.
    /// 서버에 VPN(100.64/10 등)이 함께 있으면 그 주소도 알리는데, LAN의 PC에서는 닿지 않는다.
    /// </summary>
    internal static IPAddress? PickAddress(IReadOnlyList<IPAddress> addresses) =>
        addresses.FirstOrDefault(IsPrivateLan) ?? addresses.FirstOrDefault(a => !IPAddress.IsLoopback(a));

    private static bool IsPrivateLan(IPAddress a)
    {
        if (a.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = a.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
    }

    /// <summary>"맥미니._carrij._tcp.local" → "맥미니". mDNS 이름의 '\'·'\ddd' 이스케이프도 푼다.</summary>
    internal static string InstanceLabel(string instance)
    {
        var name = instance;
        int suffix = name.IndexOf("._carrij._tcp", StringComparison.OrdinalIgnoreCase);
        if (suffix > 0) name = name[..suffix];
        var sb = new System.Text.StringBuilder(name.Length);
        for (int i = 0; i < name.Length; i++)
        {
            if (name[i] == '\\' && i + 3 < name.Length && char.IsAsciiDigit(name[i + 1]) && char.IsAsciiDigit(name[i + 2])
                && char.IsAsciiDigit(name[i + 3]))
            {
                sb.Append((char)int.Parse(name.AsSpan(i + 1, 3)));
                i += 3;
            }
            else if (name[i] == '\\' && i + 1 < name.Length)
            {
                sb.Append(name[++i]);
            }
            else
            {
                sb.Append(name[i]);
            }
        }
        return sb.ToString();
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    /// <summary>TXT 문자열("key=value")을 사전으로.</summary>
    public static Dictionary<string, string> ParseTxt(IEnumerable<string> strings)
    {
        var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in strings)
        {
            int eq = s.IndexOf('=');
            if (eq > 0) props[s[..eq]] = s[(eq + 1)..];
            else if (s.Length > 0) props[s] = "";
        }
        return props;
    }
}
