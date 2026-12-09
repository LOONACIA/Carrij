using Microsoft.Win32;

namespace Voxt;

internal enum AutostartState
{
    Off,
    On,
    /// <summary>다른 위치의 voxt.exe가 등록돼 있다 (예: Release 빌드).</summary>
    OtherPath,
    /// <summary>등록은 돼 있지만 작업 관리자의 시작 앱에서 "사용 안 함"으로 꺼져 있다.</summary>
    DisabledInTaskManager,
}

/// <summary>
/// Windows 로그인 시 자동 실행. HKCU\...\Run에 등록하고, 작업 관리자가 쓰는
/// Explorer\StartupApproved\Run 값도 읽어서 꺼져 있으면 알려 준다.
/// </summary>
internal sealed class Autostart(string exePath, string keyRoot = @"Software\Microsoft\Windows\CurrentVersion")
{
    public const string ValueName = "voxt";

    private string RunKey => keyRoot + @"\Run";
    private string ApprovedKey => keyRoot + @"\Explorer\StartupApproved\Run";

    public string Command => $"\"{exePath}\"";

    public AutostartState GetState()
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey);
        if (run?.GetValue(ValueName) is not string command) return AutostartState.Off;
        if (!string.Equals(command.Trim(), Command, StringComparison.OrdinalIgnoreCase)) return AutostartState.OtherPath;
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
        // 작업 관리자에서 끄면 첫 바이트가 홀수(03)가 된다. 켜져 있으면 02이거나 값이 없다.
        if (approved?.GetValue(ValueName) is byte[] { Length: > 0 } flags && (flags[0] & 1) == 1)
            return AutostartState.DisabledInTaskManager;
        return AutostartState.On;
    }

    /// <summary>현재 실행 파일로 등록하고, 작업 관리자에서 꺼 둔 표시도 지운다.</summary>
    public void Enable()
    {
        using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
            run.SetValue(ValueName, Command, RegistryValueKind.String);
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
        approved?.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    public void Disable()
    {
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
            run?.DeleteValue(ValueName, throwOnMissingValue: false);
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
        approved?.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
