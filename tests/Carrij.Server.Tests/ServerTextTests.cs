namespace Carrij.Server.Tests;

public sealed class ServerTextTests
{
    [Fact]
    public void TerminalLanguageUsesFirstNonemptyOverrideThenSystemLanguage()
    {
        Assert.Equal("en", ServerText.ResolveLanguage("en", "ko", "ko", "ko", "ko"));
        Assert.Equal("ko", ServerText.ResolveLanguage("", "KO_KR.UTF-8", "en", "en", "en"));
        Assert.Equal("en", ServerText.ResolveLanguage(null, "", "C", "ko", "ko"));
        Assert.Equal("ko", ServerText.ResolveLanguage(null, null, "", "ko_KR", "en"));
        Assert.Equal("ko", ServerText.ResolveLanguage(null, null, null, "", "ko-KR"));
        Assert.Equal("en", ServerText.ResolveLanguage(null, null, null, null, "fr-FR"));
    }

    [Theory]
    [InlineData("ko-KR,ko;q=0.9", true)]
    [InlineData("en;q=0.5, ko;q=0.9", true)]
    [InlineData("ko;q=0, en", false)]
    [InlineData("kok", false)]
    [InlineData("", false)]
    [InlineData(null, null)]
    [InlineData("*, ko", false)]
    [InlineData("ko, en", true)]
    public void RequestLanguageUsesHighestQualitySupportedTag(string? header, bool? korean) =>
        Assert.Equal(korean ?? (ServerText.Terminal("ko", "en") == "ko"), ServerText.RequestIsKorean(header));
}
