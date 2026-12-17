using System.Diagnostics;
using System.Runtime.InteropServices;
using Voxt.Input;
using static Voxt.Mac.MacNative;

namespace Voxt.Mac;

/// <summary>
/// 단축키(키 입력 받기)와 붙여넣기(⌘V 보내기)에 필요한 macOS 권한.
/// macOS 27.3부터 예전 "손쉬운 사용" 목록이 나뉘어, 보조 기술이 아닌 앱은 "시스템 및 앱 보호 기능 오버라이드"(모든 앱)와
/// "입력 모니터링"에서 허용한다. 앱 몇 개만 고른 허용으로는 손쉬운 사용 API는 허용으로 나오지만 키 입력을 받지도 보내지도 못한다.
/// </summary>
public static partial class MacPermissions
{
    private static bool Split => OperatingSystem.IsMacOSVersionAtLeast(27, 3);

    private const string Privacy = "x-apple.systempreferences:com.apple.preference.security?";

    /// <summary>자기 실행 파일을 이 인자로 띄우면 이 프로세스의 권한 대신 지금의 권한을 한 줄에 하나씩 적고 끝난다.</summary>
    public const string CheckArgument = "--check-keyboard-permissions";

    /// <summary>
    /// 아직 허용되지 않은 키보드 권한 (설정 창이 권한마다 "허용하기"를 보인다). macOS는 실행 중인 프로세스에는 처음 확인한
    /// 값을 계속 돌려주므로(27.3에서 확인), 실행 파일을 새로 띄워 묻는다. 그러지 못하면 이 프로세스의 값.
    /// </summary>
    public static IReadOnlyList<HotkeyPermission> Missing()
    {
        var here = MissingHere();
        if (Environment.ProcessPath is not { } exe) return here;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(exe, [CheckArgument])
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
            });
            if (process is null) return here;
            var output = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(TimeSpan.FromSeconds(3)))
            {
                process.Kill();
                return here;
            }
            if (process.ExitCode != 0) return here;
            var ids = output.Result.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return [.. All().Where(p => ids.Contains(p.Id))];
        }
        catch (Exception ex)
        {
            Log.Warn($"키보드 권한을 새로 확인하지 못함: {ex.Message}");
            return here;
        }
    }

    /// <summary>새로 물으면 모두 허용인데 이 프로세스는 아직 빠진 권한이 있다고 보는지 (다시 시작해야 반영된다).</summary>
    public static bool StaleInThisProcess() => MissingHere().Count > 0 && Missing().Count == 0;

    /// <summary><see cref="CheckArgument"/>로 띄운 프로세스: 허용되지 않은 권한 이름을 적는다.</summary>
    public static void WriteMissing()
    {
        foreach (var permission in MissingHere()) Console.WriteLine(permission.Id);
    }

    private static IReadOnlyList<HotkeyPermission> All() => [Accessibility, InputMonitoring, Override];
    private static readonly HotkeyPermission Accessibility = new(nameof(Accessibility), UiText.Current.Accessibility, UiText.Current.AccessibilityHelp, Privacy + "Privacy_Accessibility");
    private static readonly HotkeyPermission InputMonitoring = new(nameof(InputMonitoring), UiText.Current.Monitoring, UiText.Current.MonitoringHelp, Privacy + "Privacy_ListenEvent", QuitsApp: true);
    // 손쉬운 사용 주소는 27.3에서 오버라이드 화면으로 넘어간다
    private static readonly HotkeyPermission Override = new(nameof(Override), UiText.Current.Override, UiText.Current.OverrideHelp, Privacy + "Privacy_Accessibility");

    // 이 프로세스가 본 권한 (허용해도 다시 시작하기 전까지 바뀌지 않을 수 있다)
    private static IReadOnlyList<HotkeyPermission> MissingHere()
    {
        bool trusted = AXIsProcessTrusted() != 0;
        if (!Split)
            return trusted ? [] : [Accessibility];
        var missing = new List<HotkeyPermission>();
        if (!CGPreflightListenEventAccess()) missing.Add(InputMonitoring);
        if (!trusted || !CGPreflightPostEventAccess()) missing.Add(Override);
        return missing;
    }

    internal static HotkeyPermissionException KeyboardDenied()
    {
        var missing = MissingHere();
        return new(UiText.Current.MissingPermissions(string.Join(", ", missing.Select(p => p.Name))), missing);
    }

    /// <summary>키 입력을 받을 수 있는지. 없으면 macOS에 요청한다 (허용 창을 띄우거나 시스템 설정 목록에 voxt를 올림).</summary>
    internal static bool EnsureKeyboard()
    {
        bool trusted = AXIsProcessTrusted() != 0, listen = CGPreflightListenEventAccess(), post = CGPreflightPostEventAccess();
        Log.Info($"키보드 권한: 손쉬운 사용 API={trusted}, 입력 받기={listen}, 입력 보내기={post}");
        if (!trusted) Log.Info($"손쉬운 사용 권한 요청: {PromptAccessibility()}");
        if (!listen) Log.Info($"입력 받기 권한 요청: {CGRequestListenEventAccess()}");
        if (!post) Log.Info($"입력 보내기 권한 요청: {CGRequestPostEventAccess()}");
        // 27.3 전에는 손쉬운 사용만으로 키 입력을 받는다 (입력 받기 확인은 입력 모니터링만 보므로 거짓일 수 있다)
        return trusted && (listen || !Split);
    }

    /// <summary>⌘V를 보낼 수 있는지.</summary>
    internal static bool CanPost => AXIsProcessTrusted() != 0 && (!Split || CGPreflightPostEventAccess());

    [LibraryImport(CG)] [return: MarshalAs(UnmanagedType.U1)] private static partial bool CGPreflightListenEventAccess();
    [LibraryImport(CG)] [return: MarshalAs(UnmanagedType.U1)] private static partial bool CGPreflightPostEventAccess();
    [LibraryImport(CG)] [return: MarshalAs(UnmanagedType.U1)] private static partial bool CGRequestListenEventAccess();
    [LibraryImport(CG)] [return: MarshalAs(UnmanagedType.U1)] private static partial bool CGRequestPostEventAccess();
}
