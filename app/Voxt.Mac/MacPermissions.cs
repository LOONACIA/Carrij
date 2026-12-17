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

    /// <summary>
    /// 아직 허용되지 않은 키보드 권한 (설정 창이 권한마다 "허용하기"를 보인다). 손쉬운 사용 주소는 27.3에서 오버라이드 화면으로 넘어간다.
    /// </summary>
    public static IReadOnlyList<HotkeyPermission> Missing()
    {
        bool trusted = AXIsProcessTrusted() != 0;
        if (!Split)
            return trusted ? [] : [new("손쉬운 사용", "단축키를 알아채고 받아쓴 글을 붙여 넣습니다", Privacy + "Privacy_Accessibility")];
        var missing = new List<HotkeyPermission>();
        if (!CGPreflightListenEventAccess())
            missing.Add(new("입력 모니터링", "단축키를 누른 것을 알아챕니다. 켜면 macOS가 voxt를 끕니다", Privacy + "Privacy_ListenEvent"));
        if (!trusted || !CGPreflightPostEventAccess())
            missing.Add(new("시스템 및 앱 보호 기능 오버라이드", "받아쓴 글을 붙여 넣습니다. ‘모든 앱’으로 허용하세요", Privacy + "Privacy_Accessibility"));
        return missing;
    }

    internal static HotkeyPermissionException KeyboardDenied()
    {
        var missing = Missing();
        return new($"단축키 권한 없음: {string.Join(", ", missing.Select(p => p.Name))}", missing);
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
