namespace Carrij.Tests;

public class UiLanguageTests
{
    [Fact]
    public void ExplicitLanguageOverridesSystemAndOnlyKoreanDefaultsToKorean()
    {
        Assert.Equal("ko", UiText.ResolveLanguage("ko-KR", "system"));
        Assert.Equal("ko", UiText.ResolveLanguage("ko", "system"));
        Assert.Equal("en", UiText.ResolveLanguage("en-US", "system"));
        Assert.Equal("en", UiText.ResolveLanguage("ja-JP", "system"));
        Assert.Equal("en", UiText.ResolveLanguage("", "system"));
        Assert.Equal("en", UiText.ResolveLanguage(null, "system"));
        Assert.Equal("ko", UiText.ResolveLanguage("en-US", "ko"));
        Assert.Equal("en", UiText.ResolveLanguage("ko-KR", "en"));
    }
}
