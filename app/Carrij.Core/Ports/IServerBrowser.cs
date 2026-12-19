using System.Net;

namespace Carrij;

public sealed record ServiceInstance(string? Host, IReadOnlyList<IPAddress> Addresses, int Port,
    Dictionary<string, string> Properties);

/// <summary>mDNS(DNS-SD) 서비스 탐색.</summary>
public interface IServerBrowser
{
    /// <summary>찾은 인스턴스마다 콜백 (info가 null이면 주소를 따로 물어야 함). Dispose하면 멈춘다.</summary>
    IDisposable Browse(string serviceType, Action<string, ServiceInstance?> onInstance);
    Task<ServiceInstance?> ResolveAsync(string instance, TimeSpan timeout, CancellationToken ct);
}
