using System.Text.RegularExpressions;

namespace Carrij.Presentation;

public static partial class Messages
{
    /// <summary>"코드가 틀렸습니다 (4번 남음). (403)" → 끝의 상태 코드를 뺀다.</summary>
    public static string WithoutStatus(string message) => TrailingStatus().Replace(message, "");

    [GeneratedRegex(@"\s*\(\d{3}\)$")]
    private static partial Regex TrailingStatus();
}
