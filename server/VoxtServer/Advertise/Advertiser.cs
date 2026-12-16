using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace VoxtServer.Advertise;

/// <summary>
/// 원격 서버를 같은 LAN에 mDNS(<c>_voxt._tcp.local</c>)로 알린다 (설계 §6.7). TXT: id(서버 ID), v(서버 버전), model.
/// 운영체제의 mDNS 응답기에 등록한다: macOS는 <c>dns-sd -R</c>, Windows는 <c>DnsServiceRegister</c>.
/// 그 밖(Linux)은 알리지 않는다: 앱에서 주소를 직접 입력한다.
/// </summary>
internal abstract class Advertiser : IDisposable
{
    public const string ServiceType = "_voxt._tcp";

    public static Advertiser? Create(string name, string serverId, int port, string bindHost, IReadOnlyDictionary<string, string> properties)
    {
        var txt = new Dictionary<string, string> { ["id"] = serverId };
        foreach (var (k, v) in properties) txt[k] = v;
        // 인스턴스 이름의 '.'은 DNS 레이블 구분자로 읽힌다
        name = name.Replace('.', '-');
        if (OperatingSystem.IsMacOS()) return new DnsSdAdvertiser(name, port, txt);
        if (OperatingSystem.IsWindows()) return new WindowsAdvertiser(name, serverId, port, bindHost, txt);
        Log.Warn("이 운영체제에서는 mDNS로 알리지 않습니다. 앱에서 서버 주소를 직접 입력하세요.");
        return null;
    }

    public static string DefaultServerName()
    {
        var name = Dns.GetHostName().Split('.')[0];
        return string.IsNullOrEmpty(name) ? "voxt" : name;
    }

    public abstract void Start();

    public abstract void Dispose();

    private static readonly (IPAddress Net, int Bits)[] PrivateLan =
        [(IPAddress.Parse("10.0.0.0"), 8), (IPAddress.Parse("172.16.0.0"), 12), (IPAddress.Parse("192.168.0.0"), 16)];

    /// <summary>
    /// 알릴 IPv4 주소를 고른다. 루프백·링크 로컬(169.254)은 빼고, 사설 LAN 주소가 있으면 그것만 (VPN 주소(100.64/10 등)는 LAN의 PC에서 닿지 않는다).
    /// </summary>
    internal static List<IPAddress> PickAddresses(IEnumerable<IPAddress> candidates)
    {
        var usable = candidates.Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)
                                           && !InNetwork(a, IPAddress.Parse("169.254.0.0"), 16)).Distinct().ToList();
        var lan = usable.Where(a => PrivateLan.Any(n => InNetwork(a, n.Net, n.Bits))).ToList();
        return lan.Count > 0 ? lan : usable;
    }

    private static bool InNetwork(IPAddress a, IPAddress net, int bits)
    {
        uint x = (uint)IPAddress.NetworkToHostOrder(BitConverter.ToInt32(a.GetAddressBytes()));
        uint n = (uint)IPAddress.NetworkToHostOrder(BitConverter.ToInt32(net.GetAddressBytes()));
        uint mask = bits == 0 ? 0 : uint.MaxValue << (32 - bits);
        return (x & mask) == (n & mask);
    }

    /// <summary>특정 주소에 바인딩했으면 그 주소만, 0.0.0.0이면 켜져 있는 네트워크 장치의 주소 중에서 고른다.</summary>
    internal static List<IPAddress> LanAddresses(string bindHost)
    {
        if (bindHost is not ("" or "0.0.0.0" or "*")) return [IPAddress.Parse(bindHost)];
        var all = NetworkInterface.GetAllNetworkInterfaces()
            .Where(i => i.OperationalStatus == OperationalStatus.Up)
            .SelectMany(i => i.GetIPProperties().UnicastAddresses.Select(u => u.Address));
        return PickAddresses(all);
    }
}

/// <summary>
/// macOS: <c>dns-sd -R</c>를 서버가 사는 동안 띄워 둔다. 프로세스가 끝나면 mDNSResponder가 등록을 거둔다.
/// mDNSResponder는 주소가 바뀌어도 알아서 다시 알린다. 같은 이름이 있으면 "이름 (2)"처럼 바꾼다.
/// </summary>
internal sealed class DnsSdAdvertiser(string name, int port, IReadOnlyDictionary<string, string> txt) : Advertiser
{
    private Process? _process;
    private Timer? _watch;
    private volatile bool _stopped;

    public override void Start()
    {
        Spawn();
        _watch = new Timer(_ =>
        {
            if (_stopped || _process is not { HasExited: true } p) return;
            Log.Warn($"dns-sd가 종료돼 다시 등록합니다 (코드 {p.ExitCode})");
            try
            {
                Spawn();
            }
            catch (Exception ex)
            {
                Log.Error("dns-sd 다시 실행 실패", ex);
            }
        }, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
    }

    private void Spawn()
    {
        var psi = new ProcessStartInfo("dns-sd")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
        };
        foreach (var a in new[] { "-R", name, ServiceType, "local", port.ToString() }) psi.ArgumentList.Add(a);
        foreach (var (k, v) in txt) psi.ArgumentList.Add($"{k}={v}");
        var p = Process.Start(psi)!;
        p.OutputDataReceived += (_, _) => { };
        p.ErrorDataReceived += (_, _) => { };
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        _process?.Dispose();
        _process = p;
        Log.Info($"mDNS 광고 (dns-sd): {name}.{ServiceType}.local 포트 {port}");
    }

    public override void Dispose()
    {
        _stopped = true;
        _watch?.Dispose();
        if (_process is { HasExited: false } p)
        {
            p.Kill();
            p.WaitForExit(3000);
        }
        _process?.Dispose();
    }
}
