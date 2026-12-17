using Voxt.Server;

namespace Voxt.Tests;

/// <summary>원격 서버가 앱보다 예전인지 (설계 §6.7 원격 서버 업데이트): 빌드 정보는 보지 않고, 모르면 알리지 않는다.</summary>
public sealed class ServerVersionTests
{
    [Theory]
    [InlineData("0.1.0+abc1234", "0.2.0", true)]
    [InlineData("0.1.9", "0.1.10", true)] // 글자가 아니라 숫자로
    [InlineData("0.2.0+abc1234", "0.2.0", false)] // 같은 버전의 다른 빌드
    [InlineData("0.3.0", "0.2.0", false)]
    [InlineData(null, "0.2.0", false)] // 버전을 보내지 않는 옛 서버
    [InlineData("dev", "0.2.0", false)]
    public void Older_only_when_both_parse_and_the_server_is_behind(string? server, string app, bool older) =>
        Assert.Equal(older, ServerVersion.IsOlder(server, app));
}
