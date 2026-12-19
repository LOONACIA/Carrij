using System.Collections.Concurrent;
using System.Net;
using System.Runtime.InteropServices;
using Carrij.Client;

namespace Carrij.Platform;

/// <summary>
/// Windows 내장 mDNS(<c>DnsServiceBrowse</c>, Windows 10 이상)를 쓴다. 일반 DNS를 거치지 않아
/// 인터넷 회사 DNS가 <c>.local</c>을 가로채도 영향이 없고, 5353 포트를 직접 열지 않는다.
/// 서버(zeroconf)는 PTR 응답에 SRV·TXT·A를 함께 실어 보내므로 그것으로 주소를 정한다.
/// 함께 오지 않았을 때만 <c>DnsServiceResolve</c>로 따로 묻는다.
/// dnsapi.dll의 DNS-SD 함수. 콜백 컨텍스트는 포인터 대신 정수 키로 넘겨, 취소 뒤 늦게 오는 콜백도 안전하게 무시한다.
/// </summary>
internal sealed class DnsSdBrowser : IServerBrowser
{
    /// <summary>진단용: 콜백이 받은 것을 글로 알린다 (테스트에서 켬).</summary>
    internal static Action<string>? Trace;

    private const uint QueryRequestVersion1 = 1;
    private const int DnsRequestPending = 9506;
    private const ushort TypeA = 1, TypePtr = 12, TypeTxt = 16, TypeSrv = 33;
    private const int DnsFreeRecordList = 1;

    private static readonly ConcurrentDictionary<nint, Action<string, ServiceInstance?>> Browsers = new();
    private static readonly ConcurrentDictionary<nint, TaskCompletionSource<ServiceInstance?>> Resolvers = new();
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
    private struct NativeServiceInstance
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
    /// 찾는 동안 인스턴스 이름(예: "맥미니._carrij._tcp.local")마다 <paramref name="onInstance"/>를 부른다.
    /// 같은 응답에 SRV·A가 있으면 주소 정보도 함께 넘긴다. Dispose하면 멈춘다.
    /// </summary>
    public IDisposable Browse(string serviceType, Action<string, ServiceInstance?> onInstance)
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

    public async Task<ServiceInstance?> ResolveAsync(string instance, TimeSpan timeout, CancellationToken ct)
    {
        nint key = (nint)Interlocked.Increment(ref _nextKey);
        var tcs = new TaskCompletionSource<ServiceInstance?>(TaskCreationOptions.RunContinuationsAsynchronously);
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
                ServiceInstance? info = null;
                if (srv.TryGetValue(instance, out var s) && hosts.TryGetValue(s.Target, out var addrs))
                {
                    info = new ServiceInstance(s.Target, addrs, s.Port,
                        ServerDiscovery.ParseTxt(txt.TryGetValue(instance, out var t) ? t : []));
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
            var s = Marshal.PtrToStructure<NativeServiceInstance>(instance);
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
            tcs.TrySetResult(new ServiceInstance(Trim(Marshal.PtrToStringUni(s.HostName)), addresses, s.Port, ServerDiscovery.ParseTxt(strings)));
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
