using System.Text.Json;
using System.Text.RegularExpressions;

namespace Voxt;

/// <summary>
/// GitHub 릴리스 본문에서 설정 창 업데이트 카드에 보일 요약을 뽑는다 (설계 §7.2).
/// 본문은 영어, <c>---</c> 줄, 한국어 순서다. 화면 언어 부분의 첫 목록에서 항목마다 첫 문장만 쓴다.
/// </summary>
public static partial class ReleaseNotes
{
    public const int MaxItems = 3;

    public static string PageUrl(string version) => $"{Updater.RepoUrl}/releases/tag/v{version}";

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
