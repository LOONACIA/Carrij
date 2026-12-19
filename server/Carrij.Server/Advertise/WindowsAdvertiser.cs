using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Carrij.Server.Advertise;

/// <summary>
/// Windows: 내장 mDNS 응답기에 <c>DnsServiceRegister</c>(Windows 10 이상)로 등록한다.
/// 호스트 이름은 이 PC의 이름(<c>&lt;호스트 이름&gt;.local</c>)이다. 따로 지은 이름(예: Carrij-&lt;서버 ID&gt;.local)을 쓰면 Windows 응답기가
/// 그 이름의 주소를 답에 싣지 않고 물어도 답하지 않아, Windows 앱이 서버를 찾지 못한다 (Mac은 처음 알릴 때 받아 둬서 찾았다).
/// 30초마다 주소를 보고, 바뀌었으면(DHCP 갱신 등) 다시 등록한다.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsAdvertiser(string name, int port, string bindHost, IReadOnlyDictionary<string, string> txt)
    : Advertiser
{
    private readonly Lock _gate = new();
    private Registration? _current;
    private IPAddress? _address;
    private Timer? _watch;

    public override void Start()
    {
        Publish();
        _watch = new Timer(_ =>
        {
            try
            {
                Publish();
            }
            catch (Exception ex)
            {
                Log.Error("mDNS 주소 갱신 실패", ex);
            }
        }, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
    }

    private void Publish()
    {
        var address = LanAddresses(bindHost).FirstOrDefault();
        lock (_gate)
        {
            if (Equals(address, _address)) return;
            _current?.Dispose();
            _current = null;
            _address = address;
            if (address is null)
            {
                Log.Warn("알릴 LAN 주소가 없어 mDNS 광고를 멈춥니다");
                return;
            }
            _current = Registration.Register($"{name}.{ServiceType}.local", $"{Dns.GetHostName()}.local", address, port, txt);
            Log.Info($"mDNS 광고: {name}.{ServiceType}.local → {address}:{port}");
        }
    }

    public override void Dispose()
    {
        _watch?.Dispose();
        lock (_gate)
        {
            _current?.Dispose();
            _current = null;
        }
    }

    /// <summary>등록 하나. dnsapi는 요청의 인스턴스를 비동기로 쓰므로, 해제할 때까지 네이티브 메모리를 붙잡아 둔다.</summary>
    private sealed class Registration : IDisposable
    {
        private const int DnsRequestPending = 9506;

        // 네이티브가 들고 있는 동안 수집되지 않게 정적 필드로 둔다
        private static readonly RegisterComplete Callback = OnComplete;

        private static long _nextKey;
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<nint, ManualResetEventSlim> Done = new();

        private readonly nint _key = (nint)Interlocked.Increment(ref _nextKey);
        private nint _instance;
        private nint _cancel;

        public static Registration Register(string instanceName, string hostName, IPAddress address, int port,
            IReadOnlyDictionary<string, string> txt)
        {
            var keys = txt.Keys.Select(Marshal.StringToHGlobalUni).ToArray();
            var values = txt.Values.Select(Marshal.StringToHGlobalUni).ToArray();
            var ip4 = Marshal.AllocHGlobal(4);
            try
            {
                Marshal.WriteInt32(ip4, BitConverter.ToInt32(address.GetAddressBytes())); // 네트워크 바이트 순서 그대로
                var instance = DnsServiceConstructInstance(instanceName, hostName, ip4, 0, (ushort)port, 0, 0, (uint)keys.Length, keys, values);
                if (instance == 0) throw new InvalidOperationException("DnsServiceConstructInstance 실패");
                var reg = new Registration { _instance = instance, _cancel = Marshal.AllocHGlobal(IntPtr.Size) };
                Marshal.WriteIntPtr(reg._cancel, 0);
                var request = reg.Request();
                int status = DnsServiceRegister(ref request, reg._cancel);
                if (status != DnsRequestPending)
                {
                    reg.Free();
                    throw new InvalidOperationException($"DnsServiceRegister 실패 (코드 {status})");
                }
                return reg;
            }
            finally
            {
                Marshal.FreeHGlobal(ip4);
                foreach (var p in keys.Concat(values)) Marshal.FreeHGlobal(p);
            }
        }

        private RegisterRequest Request() => new()
        {
            Version = 1, // DNS_QUERY_REQUEST_VERSION1
            InterfaceIndex = 0,
            ServiceInstance = _instance,
            Callback = Marshal.GetFunctionPointerForDelegate(Callback),
            Context = _key,
        };

        private static void OnComplete(uint status, nint context, nint instance)
        {
            if (status != 0) Log.Warn($"mDNS 등록 결과: 코드 {status}");
            if (instance != 0) DnsServiceFreeInstance(instance);
            if (Done.TryGetValue(context, out var done)) done.Set();
        }

        public void Dispose()
        {
            if (_instance == 0) return;
            var request = Request();
            // 해제를 알리는 응답(goodbye)을 보낸다. 끝나면 콜백이 불리므로 그때까지 인스턴스를 붙잡아 둔다
            using var done = new ManualResetEventSlim();
            Done[_key] = done;
            bool finished = DnsServiceDeRegister(ref request, 0) != DnsRequestPending || done.Wait(TimeSpan.FromSeconds(2));
            Done.TryRemove(_key, out _);
            // 응답이 오지 않았으면 dnsapi가 아직 인스턴스를 쓰고 있을 수 있다: 풀지 않고 둔다 (프로세스가 곧 끝나므로 새는 것은 작다)
            if (finished) Free();
            else _instance = 0;
        }

        private void Free()
        {
            if (_instance != 0) DnsServiceFreeInstance(_instance);
            _instance = 0;
            if (_cancel != 0) Marshal.FreeHGlobal(_cancel);
            _cancel = 0;
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate void RegisterComplete(uint status, nint context, nint instance);

        [StructLayout(LayoutKind.Sequential)]
        private struct RegisterRequest
        {
            public uint Version;
            public uint InterfaceIndex;
            public nint ServiceInstance;
            public nint Callback;
            public nint Context;
            public nint Credentials;
            public int UnicastEnabled;
        }

        [DllImport("dnsapi.dll", CharSet = CharSet.Unicode)]
        private static extern nint DnsServiceConstructInstance(string serviceName, string hostName, nint ip4, nint ip6, ushort port,
            ushort priority, ushort weight, uint propertiesCount, nint[] keys, nint[] values);

        [DllImport("dnsapi.dll")]
        private static extern int DnsServiceRegister(ref RegisterRequest request, nint cancel);

        [DllImport("dnsapi.dll")]
        private static extern int DnsServiceDeRegister(ref RegisterRequest request, nint cancel);

        [DllImport("dnsapi.dll")]
        private static extern void DnsServiceFreeInstance(nint instance);
    }
}
