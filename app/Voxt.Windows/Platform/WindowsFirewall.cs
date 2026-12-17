using System.ComponentModel;
using System.Diagnostics;

namespace Voxt.Platform;

/// <summary>
/// 공유하는 서버의 방화벽 규칙 "voxt server": 들어오는 TCP, 개인 프로필만 (설계 §6.7).
/// 규칙을 바꾸려면 관리자 권한이 있어야 해서 netsh를 관리자 확인(UAC)으로 실행한다. 확인 창은 사용자가 공유를 누른 직후에만 뜬다.
/// </summary>
public sealed class WindowsFirewall : IFirewall
{
    public const string RuleName = "voxt server";

    public Task<bool> AllowAsync(int port) => RunElevatedAsync(
        // 같은 이름의 규칙을 먼저 지워 여러 번 켜도 하나만 남게 한다
        $"/c netsh advfirewall firewall delete rule name=\"{RuleName}\" >nul 2>&1 & " +
        $"netsh advfirewall firewall add rule name=\"{RuleName}\" dir=in action=allow protocol=TCP localport={port} profile=private");

    public Task<bool> RemoveAsync(int port) => RunElevatedAsync(
        $"/c netsh advfirewall firewall delete rule name=\"{RuleName}\" protocol=TCP localport={port}");

    private static async Task<bool> RunElevatedAsync(string arguments)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), arguments)
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            if (p is null) return false;
            await p.WaitForExitAsync();
            string action = arguments.Contains(" add ", StringComparison.Ordinal) ? "더함" : "지움";
            Log.Info($"방화벽 규칙 ({action}): 종료 코드 {p.ExitCode}");
            return p.ExitCode == 0;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // ERROR_CANCELLED: 관리자 확인을 취소함
        {
            Log.Info("방화벽 규칙: 관리자 확인을 취소함");
            return false;
        }
        catch (Win32Exception ex)
        {
            Log.Warn($"방화벽 규칙을 바꾸지 못함: {ex.Message}");
            return false;
        }
    }
}
