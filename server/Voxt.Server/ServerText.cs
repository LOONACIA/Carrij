using System.Globalization;

namespace Voxt.Server;

// 두 언어를 함께 정의하고 출력할 때 고른다. 예외의 Message는 로그용 한국어로 둔다.
internal sealed record ServerText(string Korean, string English, string? Legacy = null)
{
    private static bool IsKorean(string language) =>
        language.StartsWith("ko", StringComparison.OrdinalIgnoreCase);

    internal static string ResolveLanguage(string? voxtLang, string? lcAll, string? lcMessages,
        string? lang, string systemLanguage)
    {
        var language = new[] { voxtLang, lcAll, lcMessages, lang }
            .FirstOrDefault(value => !string.IsNullOrEmpty(value)) ?? systemLanguage;
        return IsKorean(language) ? "ko" : "en";
    }

    private static readonly string TerminalLanguage = ResolveLanguage(
        Environment.GetEnvironmentVariable("VOXT_LANG"), Environment.GetEnvironmentVariable("LC_ALL"),
        Environment.GetEnvironmentVariable("LC_MESSAGES"), Environment.GetEnvironmentVariable("LANG"),
        CultureInfo.CurrentUICulture.Name);

    public static string Terminal(string korean, string english) => TerminalLanguage == "ko" ? korean : english;

    public string ForTerminal => Terminal(Korean, English);

    // 옛 앱은 헤더 없이 요청하고 message를 그대로 보여 준다.
    public string ForRequest(string? acceptLanguage) =>
        acceptLanguage is null ? Legacy ?? Korean : IsKorean(acceptLanguage) ? Korean : English;
}
