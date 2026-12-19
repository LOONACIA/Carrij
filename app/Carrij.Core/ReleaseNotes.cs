using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Carrij;

/// <summary>
/// GitHub 릴리스 본문에서 설정 창 업데이트 카드에 보일 요약을 뽑는다 (설계 §7.2).
/// 본문은 영어, <c>---</c> 줄, 한국어 순서다. 화면 언어 부분의 첫 목록에서 항목마다 첫 문장만 쓴다.
/// </summary>
public static partial class ReleaseNotes
{
    public const int MaxItems = 3;

    private static readonly ConcurrentDictionary<string, Task<IReadOnlyList<string>>> Fetched = new();

    public static string PageUrl(string version) => $"{Updater.RepoUrl}/releases/tag/v{version}";

    /// <summary>
    /// 그 버전의 GitHub 릴리스 본문을 받아 화면 언어로 요약한다. 버전마다 한 번만 받는다 (앱 카드와 서버 카드가 함께 쓴다).
    /// 실패하면 빈 목록: 알림은 요약 없이 그대로 낸다.
    /// </summary>
    public static Task<IReadOnlyList<string>> FetchAsync(string version) => Fetched.GetOrAdd(version, DownloadAsync);

    private static async Task<IReadOnlyList<string>> DownloadAsync(string version)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("carrij");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            var repo = new Uri(Updater.RepoUrl).AbsolutePath.Trim('/');
            var json = await http.GetStringAsync($"https://api.github.com/repos/{repo}/releases/tags/v{version}");
            return Summarize(BodyFromJson(json), UiText.Current.LanguageCode);
        }
        catch (Exception ex)
        {
            Log.Warn($"릴리스 노트 {version}을 받지 못함: {ex.Message}");
            Fetched.TryRemove(version, out _); // 다음에 다시
            return [];
        }
    }

    /// <summary>요약할 항목이 없으면 빈 목록.</summary>
    public static IReadOnlyList<string> Summarize(string? body, string languageCode)
    {
        if (string.IsNullOrWhiteSpace(body)) return [];
        var lines = body.ReplaceLineEndings("\n").Split('\n');
        int divider = Array.FindIndex(lines, l => l.Trim() == "---");
        // 한국어는 구분선 뒤. 구분선이 없으면 한 언어뿐인 노트로 보고 그대로 쓴다
        var section = divider < 0 ? lines
            : languageCode == "ko" ? lines[(divider + 1)..] : lines[..divider];

        var items = new List<string>();
        foreach (var raw in section)
        {
            var line = raw.Trim();
            if (line.StartsWith("- ") || line.StartsWith("* "))
            {
                var text = FirstSentence(Plain(line[2..].Trim()));
                if (text.Length > 0) items.Add(text);
                if (items.Count == MaxItems) break;
            }
            else if (items.Count > 0 && line.Length > 0) break; // 첫 목록만
        }
        return items;
    }

    /// <summary>GitHub API가 돌려준 릴리스 JSON에서 본문(<c>body</c>)을 꺼낸다.</summary>
    public static string? BodyFromJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String
            ? body.GetString() : null;
    }

    private static string Plain(string markdown)
    {
        var text = Link().Replace(markdown, "$1");
        return text.Replace("**", "").Replace("`", "");
    }

    /// <summary>". "에서 자른다 ("4.3초"처럼 숫자 사이의 점은 자르지 않는다). 마침표는 남긴다.</summary>
    private static string FirstSentence(string text)
    {
        int end = text.IndexOf(". ", StringComparison.Ordinal);
        return end < 0 ? text : text[..(end + 1)];
    }

    [GeneratedRegex(@"\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex Link();
}
