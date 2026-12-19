namespace Carrij.Client;

/// <summary>서버와 앱의 버전 견주기 (설계 §6.7 원격 서버 업데이트). 빌드 정보(+커밋)와 시험판 꼬리표(-rc)는 보지 않는다.</summary>
public static class ServerVersion
{
    /// <summary>서버가 앱보다 예전 버전인지. 둘 중 하나라도 읽을 수 없으면 false (모르면 알리지 않는다).</summary>
    public static bool IsOlder(string? server, string? app) =>
        Core(server) is { } s && Core(app) is { } a && s < a;

    /// <summary>"0.1.0+abc123" → "0.1.0". 읽을 수 없으면 그대로.</summary>
    public static string Display(string version) => Core(version)?.ToString(3) ?? version;

    private static Version? Core(string? version)
    {
        if (string.IsNullOrWhiteSpace(version)) return null;
        var core = version.Trim().Split('+', '-')[0];
        return Version.TryParse(core, out var v) ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : null;
    }
}
