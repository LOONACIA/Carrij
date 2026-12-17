namespace Voxt.Server.Tests;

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
}
