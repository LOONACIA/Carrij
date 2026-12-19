namespace Carrij;

/// <summary>
/// 다른 PC가 이 PC의 서버에 닿게 들어오는 연결을 허용한다 (설계 §6.7 "Windows PC가 서버를 공유").
/// 관리자 확인이 필요할 수 있다. 사용자가 취소하거나 실패하면 false.
/// </summary>
public interface IFirewall
{
    Task<bool> AllowAsync(int port);
    Task<bool> RemoveAsync(int port);

    /// <summary>
    /// 지금 연결된 네트워크 중 "공용"인 것의 이름. 방화벽 규칙은 개인 네트워크에만 열어서, 공용이면 다른 PC가 닿지 못한다.
    /// 알 수 없으면 빈 목록.
    /// </summary>
    IReadOnlyList<string> PublicNetworks();
}
