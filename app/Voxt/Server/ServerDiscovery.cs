using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Voxt.Server;

/// <summary>mDNS로 찾은 voxt 원격 서버.</summary>
internal sealed record DiscoveredServer(string Instance, string Name, string? Id, IPAddress Address, int Port,
    string? Model, string? Version)
{
    public Uri BaseUri => new($"http://{Address}:{Port}/");
}

/// <summary>
/// 같은 LAN의 voxt 원격 서버(<c>_voxt._tcp.local</c>)를 찾는다 (설계 §6.7).
/// Windows 내장 mDNS(<c>DnsServiceBrowse</c>, Windows 10 이상)를 쓴다. 일반 DNS를 거치지 않아
/// 인터넷 회사 DNS가 <c>.local</c>을 가로채도 영향이 없고, 5353 포트를 직접 열지 않는다.
/// 서버(zeroconf)는 PTR 응답에 SRV·TXT·A를 함께 실어 보내므로 그것으로 주소를 정한다.
/// 함께 오지 않았을 때만 <c>DnsServiceResolve</c>로 따로 묻는다.
/// </summary>
internal static class ServerDiscovery
{
    public const string ServiceType = "_voxt._tcp.local";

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
    public static async Task<IReadOnlyList<DiscoveredServer>> BrowseAsync(TimeSpan duration, Action<DiscoveredServer>? found,
        CancellationToken ct)
    {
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

        void OnInstance(string instance, Native.Instance? info)
        {
            if (info is not null && ToServer(instance, info) is { } server)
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

        using (Native.Browse(ServiceType, OnInstance))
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

    /// <summary>서버 ID로 찾는다. 찾으면 바로 끝낸다.</summary>
    public static async Task<DiscoveredServer?> FindByIdAsync(string id, TimeSpan timeout, CancellationToken ct)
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

    public static async Task<DiscoveredServer?> ResolveAsync(string instance, TimeSpan timeout, CancellationToken ct)
    {
        var info = await Native.ResolveAsync(instance, timeout, ct);
        return info is null ? null : ToServer(instance, info);
    }

    internal static DiscoveredServer? ToServer(string instance, Native.Instance info)
    {
        var address = PickAddress(info.Addresses);
        if (address is null || info.Port == 0) return null;
        info.Properties.TryGetValue("id", out var id);
        info.Properties.TryGetValue("model", out var model);
        info.Properties.TryGetValue("v", out var version);
        return new DiscoveredServer(instance, InstanceLabel(instance), NullIfEmpty(id), address, info.Port,
            NullIfEmpty(model), NullIfEmpty(version));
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

    /// <summary>"맥미니._voxt._tcp.local" → "맥미니". mDNS 이름의 '\'·'\ddd' 이스케이프도 푼다.</summary>
    internal static string InstanceLabel(string instance)
    {
        var name = instance;
        int suffix = name.IndexOf("._voxt._tcp", StringComparison.OrdinalIgnoreCase);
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
    internal static Dictionary<string, string> ParseTxt(IEnumerable<string> strings)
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

    /// <summary>dnsapi.dll의 DNS-SD 함수. 콜백 컨텍스트는 포인터 대신 정수 키로 넘겨, 취소 뒤 늦게 오는 콜백도 안전하게 무시한다.</summary>
    internal static class Native
    {
        internal sealed record Instance(string? Host, IReadOnlyList<IPAddress> Addresses, int Port,
            Dictionary<string, string> Properties);

        /// <summary>진단용: 콜백이 받은 것을 글로 알린다 (테스트에서 켬).</summary>
        internal static Action<string>? Trace;

        private const uint QueryRequestVersion1 = 1;
        private const int DnsRequestPending = 9506;
        private const ushort TypeA = 1, TypePtr = 12, TypeTxt = 16, TypeSrv = 33;
        private const int DnsFreeRecordList = 1;

        private static readonly ConcurrentDictionary<nint, Action<string, Instance?>> Browsers = new();
        private static readonly ConcurrentDictionary<nint, TaskCompletionSource<Instance?>> Resolvers = new();
        private static long _nextKey;

        // 네이티브가 들고 있는 동안 수집되지 않게 정적 필드로 둔다
        private static readonly BrowseCallback BrowseCallbackDelegate = OnBrowse;
        private static readonly ResolveCallback ResolveCallbackDelegate = OnResolve;

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate void BrowseCallback(uint status, nint context, nint records);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate void ResolveCallback(uint status, nint context, nint instance);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Request
        {
            public uint Version;
            public uint InterfaceIndex;
            public string QueryName;
            public nint Callback;
            public nint Context;
        }

        /// <summary>
        /// DNS_SERVICE_CANCEL. dnsapi는 이 주소를 질의가 끝나거나 취소될 때까지 붙잡고 쓴다 ("must remain valid").
        /// 그래서 관리 힙(람다·async가 붙잡은 지역 변수는 GC가 옮길 수 있다)이 아닌 고정 메모리에 둔다.
        /// 예전에는 ref로 넘긴 지역 변수였고, GC가 그 자리를 옮기면 dnsapi가 옛 주소에 써서 힙이 깨졌다 (0x80131506).
        /// </summary>
        private sealed class CancelHandle : IDisposable
        {
            private nint _ptr = Marshal.AllocHGlobal(IntPtr.Size);

            public CancelHandle() => Marshal.WriteIntPtr(_ptr, 0);

            public nint Ptr => _ptr;

            public void Dispose()
            {
                var ptr = Interlocked.Exchange(ref _ptr, 0);
                if (ptr != 0) Marshal.FreeHGlobal(ptr);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ServiceInstance
        {
            public nint InstanceName;
            public nint HostName;
            public nint Ip4Address; // IP4_ADDRESS*
            public nint Ip6Address;
            public ushort Port;
            public ushort Priority;
            public ushort Weight;
            public uint PropertyCount;
            public nint Keys;
            public nint Values;
            public uint InterfaceIndex;
        }

        [DllImport("dnsapi.dll", CharSet = CharSet.Unicode)]
        private static extern int DnsServiceBrowse(ref Request request, nint cancel);

        [DllImport("dnsapi.dll")]
        private static extern int DnsServiceBrowseCancel(nint cancel);

        [DllImport("dnsapi.dll", CharSet = CharSet.Unicode)]
        private static extern int DnsServiceResolve(ref Request request, nint cancel);

        [DllImport("dnsapi.dll")]
        private static extern int DnsServiceResolveCancel(nint cancel);

        [DllImport("dnsapi.dll")]
        private static extern void DnsServiceFreeInstance(nint instance);

        [DllImport("dnsapi.dll")]
        private static extern void DnsRecordListFree(nint records, int freeType);

        /// <summary>
        /// 찾는 동안 인스턴스 이름(예: "맥미니._voxt._tcp.local")마다 <paramref name="onInstance"/>를 부른다.
        /// 같은 응답에 SRV·A가 있으면 주소 정보도 함께 넘긴다. Dispose하면 멈춘다.
        /// </summary>
        public static IDisposable Browse(string serviceType, Action<string, Instance?> onInstance)
        {
            nint key = (nint)Interlocked.Increment(ref _nextKey);
            Browsers[key] = onInstance;
            var request = new Request
            {
                Version = QueryRequestVersion1,
                QueryName = serviceType,
                Callback = Marshal.GetFunctionPointerForDelegate(BrowseCallbackDelegate),
                Context = key,
            };
            var cancel = new CancelHandle();
            int status = DnsServiceBrowse(ref request, cancel.Ptr);
            if (status != DnsRequestPending)
            {
                cancel.Dispose();
                Browsers.TryRemove(key, out _);
                Log.Warn($"mDNS 찾기를 시작하지 못함 (DnsServiceBrowse {status})");
                return new Stopper(null);
            }
            return new Stopper(() =>
            {
                Browsers.TryRemove(key, out _);
                DnsServiceBrowseCancel(cancel.Ptr);
                cancel.Dispose(); // 취소가 끝났으니 더는 쓰지 않는다
            });
        }

        public static async Task<Instance?> ResolveAsync(string instance, TimeSpan timeout, CancellationToken ct)
        {
            nint key = (nint)Interlocked.Increment(ref _nextKey);
            var tcs = new TaskCompletionSource<Instance?>(TaskCreationOptions.RunContinuationsAsynchronously);
            Resolvers[key] = tcs;
            var request = new Request
            {
                Version = QueryRequestVersion1,
                QueryName = instance,
                Callback = Marshal.GetFunctionPointerForDelegate(ResolveCallbackDelegate),
                Context = key,
            };
            var cancel = new CancelHandle();
            int status = DnsServiceResolve(ref request, cancel.Ptr);
            if (status != DnsRequestPending)
            {
                cancel.Dispose();
                Resolvers.TryRemove(key, out _);
                return null;
            }
            try
            {
                return await tcs.Task.WaitAsync(timeout, ct);
            }
            catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
            {
                // 콜백이 아직 안 왔으면 질의를 취소한다. 이미 왔으면(TryRemove 실패) 질의가 끝난 것
                if (Resolvers.TryRemove(key, out _)) DnsServiceResolveCancel(cancel.Ptr);
                if (ex is OperationCanceledException) throw;
                return null;
            }
            finally
            {
                cancel.Dispose(); // 끝났거나 취소했다
            }
        }

        // DNS_RECORDW (x64·x86 공통 배치): pNext, pName, wType(WORD), wDataLength, Flags(DWORD), dwTtl, dwReserved, Data
        private static int TypeOffset => 2 * IntPtr.Size;
        private static int DataOffset => 2 * IntPtr.Size + 16;

        private static void OnBrowse(uint status, nint context, nint records)
        {
            try
            {
                Trace?.Invoke($"browse status={status} records={records != 0}");
                if (status != 0 || records == 0 || !Browsers.TryGetValue(context, out var onInstance)) return;

                var instances = new List<string>();
                var srv = new Dictionary<string, (string Target, int Port)>(StringComparer.OrdinalIgnoreCase);
                var txt = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                var hosts = new Dictionary<string, List<IPAddress>>(StringComparer.OrdinalIgnoreCase);
                for (nint r = records; r != 0; r = Marshal.ReadIntPtr(r))
                {
                    var name = Trim(Marshal.PtrToStringUni(Marshal.ReadIntPtr(r, IntPtr.Size)));
                    ushort type = (ushort)Marshal.ReadInt16(r, TypeOffset);
                    nint data = r + DataOffset;
                    Trace?.Invoke($"  record type={type} name={name}");
                    switch (type)
                    {
                        case TypePtr:
                            var target = Trim(Marshal.PtrToStringUni(Marshal.ReadIntPtr(data)));
                            if (target.Length > 0) instances.Add(target);
                            break;
                        case TypeSrv:
                            // DNS_SRV_DATAW: pNameTarget, wPriority, wWeight, wPort, Pad
                            var host = Trim(Marshal.PtrToStringUni(Marshal.ReadIntPtr(data)));
                            int port = (ushort)Marshal.ReadInt16(data, IntPtr.Size + 4);
                            srv[name] = (host, port);
                            break;
                        case TypeTxt:
                            // DNS_TXT_DATAW: dwStringCount, pStringArray[] (포인터 정렬)
                            int count = Marshal.ReadInt32(data);
                            var list = txt.TryGetValue(name, out var l) ? l : txt[name] = [];
                            for (int i = 0; i < count; i++)
                            {
                                var s = Marshal.PtrToStringUni(Marshal.ReadIntPtr(data, IntPtr.Size + i * IntPtr.Size));
                                if (s is not null) list.Add(s);
                            }
                            break;
                        case TypeA:
                            var ip = new IPAddress((uint)Marshal.ReadInt32(data));
                            (hosts.TryGetValue(name, out var a) ? a : hosts[name] = []).Add(ip);
                            break;
                    }
                }

                foreach (var instance in instances.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    Instance? info = null;
                    if (srv.TryGetValue(instance, out var s) && hosts.TryGetValue(s.Target, out var addrs))
                    {
                        info = new Instance(s.Target, addrs, s.Port,
                            ParseTxt(txt.TryGetValue(instance, out var t) ? t : []));
                    }
                    onInstance(instance, info);
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"mDNS 응답 처리 오류: {ex.Message}");
            }
            finally
            {
                if (records != 0) DnsRecordListFree(records, DnsFreeRecordList);
            }
        }

        private static void OnResolve(uint status, nint context, nint instance)
        {
            try
            {
                Trace?.Invoke($"resolve status={status} instance={instance != 0}");
                if (!Resolvers.TryRemove(context, out var tcs)) return;
                if (status != 0 || instance == 0)
                {
                    tcs.TrySetResult(null);
                    return;
                }
                var s = Marshal.PtrToStructure<ServiceInstance>(instance);
                var addresses = new List<IPAddress>();
                if (s.Ip4Address != 0)
                {
                    // IP4_ADDRESS는 네트워크 바이트 순서의 DWORD
                    uint raw = (uint)Marshal.ReadInt32(s.Ip4Address);
                    if (raw != 0) addresses.Add(new IPAddress(raw));
                }
                var strings = new List<string>();
                for (int i = 0; i < s.PropertyCount; i++)
                {
                    var k = Marshal.PtrToStringUni(Marshal.ReadIntPtr(s.Keys, i * IntPtr.Size));
                    var v = s.Values == 0 ? null : Marshal.PtrToStringUni(Marshal.ReadIntPtr(s.Values, i * IntPtr.Size));
                    if (!string.IsNullOrEmpty(k)) strings.Add($"{k}={v}");
                }
                tcs.TrySetResult(new Instance(Trim(Marshal.PtrToStringUni(s.HostName)), addresses, s.Port, ParseTxt(strings)));
            }
            catch (Exception ex)
            {
                Log.Warn($"mDNS 주소 확인 오류: {ex.Message}");
            }
            finally
            {
                if (instance != 0) DnsServiceFreeInstance(instance);
            }
        }

        private static string Trim(string? name) => (name ?? "").TrimEnd('.');

        private sealed class Stopper(Action? stop) : IDisposable
        {
            private Action? _stop = stop;

            public void Dispose() => Interlocked.Exchange(ref _stop, null)?.Invoke();
        }
    }
}
