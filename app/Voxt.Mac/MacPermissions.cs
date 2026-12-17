using System.Runtime.InteropServices;
using static Voxt.Mac.MacNative;

namespace Voxt.Mac;

/// <summary>
/// 단축키(키 입력 받기)와 붙여넣기(⌘V 보내기)에 필요한 macOS 권한.
/// macOS 27.3부터 예전 "손쉬운 사용" 목록이 나뉘어, 보조 기술이 아닌 앱은 "시스템 및 앱 보호 기능 오버라이드"(모든 앱)와
/// "입력 모니터링"에서 허용한다. 앱 몇 개만 고른 허용으로는 손쉬운 사용 API는 허용으로 나오지만 키 입력을 받지도 보내지도 못한다.
/// </summary>
internal static partial class MacPermissions
{
    private static bool Split => OperatingSystem.IsMacOSVersionAtLeast(27, 3);

    internal static string KeyboardGuide => Split
        ? "단축키에는 권한이 필요합니다. 시스템 설정 → 개인정보 보호 및 보안에서 voxt를 ‘시스템 및 앱 보호 기능 오버라이드’(모든 앱)와 ‘입력 모니터링’에 허용하세요. 입력 모니터링을 켜면 macOS가 voxt를 끄니, Spotlight(⌘Space)에서 voxt를 다시 여세요."
        : "단축키에는 권한이 필요합니다. 시스템 설정 → 개인정보 보호 및 보안 → 손쉬운 사용에서 voxt를 허용한 뒤 Spotlight(⌘Space)에서 voxt를 다시 여세요.";

    /// <summary>허용할 곳: 27.3부터는 voxt가 이미 올라와 있는 입력 모니터링 (오버라이드는 그 옆 목록에서 + 로 더함).</summary>
    internal static string KeyboardSettingsUri => Split
        ? "x-apple.systempreferences:com.apple.preference.security?Privacy_ListenEvent"
        : "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility";

    internal static Voxt.Input.HotkeyPermissionException KeyboardDenied() => new(KeyboardGuide, KeyboardSettingsUri);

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
