using System.Buffers.Binary;
using System.Net;
using System.Runtime.InteropServices;
using Carrij.Client;

namespace Carrij.Mac;

public sealed partial class MacDnsSdBrowser : IServerBrowser
{
    private const string SystemLib = "/usr/lib/libSystem.dylib";
    private const uint Add = 2, IPv4 = 1, IPv6 = 2;

    public IDisposable Browse(string serviceType, Action<string, ServiceInstance?> onInstance)
    {
        string type = serviceType.TrimEnd('.');
        if (type.EndsWith(".local", StringComparison.OrdinalIgnoreCase)) type = type[..^6];
        var subscription = new Subscription(type, onInstance);
        _ = Task.Run(subscription.Run);
        return subscription;
    }

    private sealed class Instance
    {
        public HashSet<uint> Interfaces { get; } = [];
        public CancellationTokenSource? Query;
        public ServiceInstance? Last;
        public bool Published;
    }

    private sealed class Subscription(string type, Action<string, ServiceInstance?> onInstance) : IDisposable
    {
        private readonly Lock _gate = new();
        private readonly CancellationTokenSource _stop = new();
        private readonly Dictionary<string, Instance> _instances = new(StringComparer.OrdinalIgnoreCase);
        private bool _disposed;

        public void Dispose()
        {
            // 같은 스레드에서 다시 들어올 수 있어 onInstance 안에서도 해제할 수 있다.
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                _stop.Cancel();
                foreach (var entry in _instances.Values) entry.Query?.Cancel();
            }
        }

        public void Run()
        {
            bool failed = false;
            BrowseReply reply = (_, flags, index, error, namePtr, _, _, _) =>
            {
                if (error != 0) { failed = true; return; }
                Update(Utf8(namePtr), index, (flags & Add) != 0);
            };
            try
            {
                int error = DNSServiceBrowse(out var service, 0, 0, type, "local.", Pointer(reply), 0);
                if (error != 0) { Log.Warn($"mDNS 찾기를 시작하지 못함 (DNSServiceBrowse {error})"); return; }
                Pump(service, reply, () => failed, _stop.Token);
            }
            finally
            {
                Dispose();
                _stop.Dispose();
            }
        }

        private void Update(string name, uint index, bool added)
        {
            lock (_gate)
            {
                if (_disposed) return;
                if (!_instances.TryGetValue(name, out var entry))
                {
                    if (!added) return;
                    _instances[name] = entry = new Instance();
                }
                if (added) entry.Interfaces.Add(index);
                else if (!entry.Interfaces.Remove(index)) return;
                entry.Query?.Cancel();
                if (entry.Interfaces.Count == 0)
                {
                    // Core에서 null은 사라짐이 아니라 재조회 요청이다.
                    _instances.Remove(name);
                    return;
                }
                var query = entry.Query = new CancellationTokenSource();
                _ = Task.Run(() => Query(name, entry, query));
            }
        }

        private void Query(string name, Instance entry, CancellationTokenSource query)
        {
            void Publish(ServiceInstance? info)
            {
                lock (_gate)
                {
                    if (_disposed || query.IsCancellationRequested) return;
                    if (entry.Published && Same(entry.Last, info)) return;
                    entry.Published = true;
                    entry.Last = info;
                    onInstance($"{name.Replace("\\", "\\\\")}.{type}.local", info);
                }
            }

            try
            {
                Resolve(name, type, "local.", TimeSpan.FromSeconds(3), query.Token, Publish);
            }
            catch (Exception ex) { Log.Warn($"mDNS 주소 조회 실패: {ex.Message}"); }
            finally
            {
                lock (_gate)
                {
                    if (entry.Query == query) entry.Query = null;
                    query.Dispose();
                }
            }
        }

        private static bool Same(ServiceInstance? a, ServiceInstance? b) =>
            a == null || b == null ? a == b :
            a.Host == b.Host && a.Port == b.Port && a.Addresses.ToHashSet().SetEquals(b.Addresses)
            && a.Properties.Count == b.Properties.Count
            && a.Properties.All(pair => b.Properties.TryGetValue(pair.Key, out var value) && value == pair.Value);
    }

    public Task<ServiceInstance?> ResolveAsync(string instance, TimeSpan timeout, CancellationToken ct) =>
        Task.Run(() =>
        {
            string full = instance.TrimEnd('.');
            int protocol = full.LastIndexOf("._tcp.", StringComparison.OrdinalIgnoreCase);
            if (protocol < 0) protocol = full.LastIndexOf("._udp.", StringComparison.OrdinalIgnoreCase);
            if (protocol <= 0) return null;
            int service = full.LastIndexOf("._", protocol - 1, StringComparison.Ordinal);
            if (service <= 0) return null;
            string name = full[..service].Replace("\\\\", "\\");
            var result = Resolve(name, full[(service + 1)..(protocol + 5)], full[(protocol + 6)..] + ".", timeout, ct);
            ct.ThrowIfCancellationRequested();
            return result;
        }, ct);

    private static ServiceInstance? Resolve(string name, string type, string domain, TimeSpan timeout,
        CancellationToken ct, Action<ServiceInstance?>? publish = null)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stop.CancelAfter(timeout);
        string? host = null;
        int port = 0;
        bool done = false;
        var txt = new List<string>();
        ResolveReply resolved = (_, _, _, error, _, target, networkPort, length, data, _) =>
        {
            done = true;
            if (error != 0) return;
            host = Utf8(target);
            port = BinaryPrimitives.ReverseEndianness(networkPort);
            for (int offset = 0; offset < length;)
            {
                int count = Marshal.ReadByte(data, offset++);
                if (offset + count > length) break;
                txt.Add(Marshal.PtrToStringUTF8(data + offset, count)!);
                offset += count;
            }
        };
        if (DNSServiceResolve(out var service, 0, 0, name, type, domain, Pointer(resolved), 0) != 0)
        {
            publish?.Invoke(null);
            return null;
        }
        Pump(service, resolved, () => done, stop.Token);
        if (host == null || stop.IsCancellationRequested)
        {
            publish?.Invoke(null);
            return null;
        }

        // MoreComing은 한 묶음의 끝만 나타낸다. 다른 인터페이스와 주소 종류의 응답도 기다린다.
        var addresses = new HashSet<(uint Interface, IPAddress Address)>();
        long? changed = null;
        AddressReply address = (_, flags, iface, error, _, sockaddr, _, _) =>
        {
            if (error != 0 || sockaddr == 0) return;
            IPAddress ip;
            switch (Marshal.ReadByte(sockaddr, 1))
            {
                case 2: // sockaddr_in
                    ip = new IPAddress((uint)Marshal.ReadInt32(sockaddr, 4));
                    break;
                case 30: // sockaddr_in6
                    var bytes = new byte[16];
                    Marshal.Copy(sockaddr + 8, bytes, 0, bytes.Length);
                    ip = new IPAddress(bytes, (uint)Marshal.ReadInt32(sockaddr, 24));
                    if (ip.IsIPv6LinkLocal && ip.ScopeId == 0) ip.ScopeId = iface;
                    break;
                default: return;
            }
            if ((flags & Add) != 0 ? addresses.Add((iface, ip)) : addresses.Remove((iface, ip)))
                changed = Environment.TickCount64;
        };

        ServiceInstance? Snapshot() => addresses.Count == 0 ? null :
            new(host.TrimEnd('.'), [.. addresses.Select(a => a.Address).Distinct()], port, ServerDiscovery.ParseTxt(txt));

        bool initial = true;
        bool Collected()
        {
            // 주소 응답이 없으면 Core가 직접 재조회할 기회를 준다.
            bool timedOut = initial && stop.IsCancellationRequested;
            if (!timedOut && (changed == null || Environment.TickCount64 - changed < 300)) return false;
            if (publish == null) return true;
            initial = false;
            changed = null;
            publish(Snapshot());
            return false;
        }

        if (DNSServiceGetAddrInfo(out service, 0, 0, IPv4 | IPv6, host, Pointer(address), 0) != 0)
        {
            publish?.Invoke(null);
            return null;
        }
        // Browse는 구독이 끝날 때까지 주소 변경도 받는다.
        Pump(service, address, Collected, publish == null ? stop.Token : ct);
        return Snapshot();
    }

    // DNSServiceProcessResult가 동기적으로 콜백을 부른다. 같은 스레드에서만 ref를 해제한다.
    private static void Pump(nint service, Delegate callback, Func<bool> done, CancellationToken ct)
    {
        try
        {
            var descriptor = new PollFd { Fd = DNSServiceRefSockFD(service), Events = 1 };
            if (descriptor.Fd < 0) return;
            while (!ct.IsCancellationRequested && !done())
            {
                int n = poll(ref descriptor, 1, 100);
                if (n < 0 && Marshal.GetLastPInvokeError() == 4) continue; // EINTR
                if (n < 0 || (n > 0 && DNSServiceProcessResult(service) != 0)) break;
            }
        }
        finally
        {
            DNSServiceRefDeallocate(service);
            GC.KeepAlive(callback);
        }
    }

    private static string Utf8(nint value) => Marshal.PtrToStringUTF8(value)!;
    private static nint Pointer(Delegate callback) => Marshal.GetFunctionPointerForDelegate(callback);
    private delegate void BrowseReply(nint sd, uint flags, uint index, int error, nint name, nint type, nint domain, nint context);
    private delegate void ResolveReply(nint sd, uint flags, uint index, int error, nint full, nint host, ushort port, ushort size, nint txt, nint context);
    private delegate void AddressReply(nint sd, uint flags, uint index, int error, nint host, nint address, uint ttl, nint context);

    [StructLayout(LayoutKind.Sequential)]
    private struct PollFd { public int Fd; public short Events, Returned; }

    [LibraryImport(SystemLib, SetLastError = true)]
    private static partial int poll(ref PollFd descriptor, uint count, int timeout);
    [LibraryImport(SystemLib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int DNSServiceBrowse(out nint service, uint flags, uint index, string type, string domain, nint callback, nint context);
    [LibraryImport(SystemLib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int DNSServiceResolve(out nint service, uint flags, uint index, string name, string type, string domain, nint callback, nint context);
    [LibraryImport(SystemLib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int DNSServiceGetAddrInfo(out nint service, uint flags, uint index, uint protocol, string host, nint callback, nint context);
    [LibraryImport(SystemLib)]
    private static partial int DNSServiceRefSockFD(nint service);
    [LibraryImport(SystemLib)]
    private static partial int DNSServiceProcessResult(nint service);
    [LibraryImport(SystemLib)]
    private static partial void DNSServiceRefDeallocate(nint service);
}
