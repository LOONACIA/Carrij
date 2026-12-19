using System.Runtime.InteropServices;
using Carrij.Native;

namespace Carrij.Output;

/// <summary>
/// 프로세스 무결성 수준 비교. 대상 창이 Carrij보다 높으면(관리자 권한 등) Windows UIPI 때문에
/// SendInput이 막히고, 막혀도 반환값으로는 알 수 없다.
/// </summary>
internal static class IntegrityLevel
{
    /// <summary>대상 창의 무결성 수준이 Carrij보다 높거나 확인할 수 없으면 true.</summary>
    public static bool IsHigherThanSelf(IntPtr hwnd)
    {
        Win32.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0) return true;
        int? self = GetRid(Win32.GetCurrentProcess());
        IntPtr process = Win32.OpenProcess(Win32.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (process == 0) return true;
        try
        {
            int? target = GetRid(process);
            // 관리자 권한 프로세스는 토큰을 열 수 없는 경우가 많다 → 높은 것으로 본다
            return target is null || self is null || target > self;
        }
        finally
        {
            Win32.CloseHandle(process);
        }
    }

    private static int? GetRid(IntPtr process)
    {
        if (!Win32.OpenProcessToken(process, Win32.TOKEN_QUERY, out var token)) return null;
        try
        {
            Win32.GetTokenInformation(token, Win32.TokenIntegrityLevel, IntPtr.Zero, 0, out int size);
            if (size <= 0) return null;
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                if (!Win32.GetTokenInformation(token, Win32.TokenIntegrityLevel, buffer, size, out _)) return null;
                IntPtr sid = Marshal.ReadIntPtr(buffer); // TOKEN_MANDATORY_LABEL.Label.Sid
                int count = Marshal.ReadByte(Win32.GetSidSubAuthorityCount(sid));
                return Marshal.ReadInt32(Win32.GetSidSubAuthority(sid, (uint)(count - 1)));
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            Win32.CloseHandle(token);
        }
    }
}
