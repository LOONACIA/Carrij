using System.Runtime.InteropServices;
using static Carrij.Mac.MacNative;

namespace Carrij.Mac;

/// <summary>앱 활성화와 오버레이 창 설정. 화면 기술(Avalonia)과 무관하게 NSWindow 포인터만 받는다.</summary>
public static partial class MacWindows
{
    private const nint StatusWindowLevel = 25; // NSStatusWindowLevel: 다른 앱의 창과 전체 화면 위
    // NSWindowCollectionBehavior: 모든 데스크톱 공간 | 공간을 바꿔도 제자리 | 창 순환에서 빠짐 | 전체 화면 앱 위
    private const nint OverlayBehavior = (1 << 0) | (1 << 4) | (1 << 6) | (1 << 8);

    static MacWindows() => NativeLibrary.Load("/System/Library/Frameworks/AppKit.framework/AppKit");

    /// <summary>메뉴 막대 앱은 창을 열어도 앞으로 오지 않는다. 사용자가 설정 창을 열 때만 부른다.</summary>
    public static void ActivateApp()
    {
        using var pool = new Pool();
        Send(Send(Class("NSApplication"), Sel("sharedApplication")), Sel("activateIgnoringOtherApps:"), 1);
    }

    /// <summary>오버레이: 클릭을 아래 창으로 통과시키고, 앱이 비활성이어도 숨지 않으며, 모든 공간과 전체 화면 위에 뜬다.</summary>
    public static void ConfigureOverlay(nint window)
    {
        if (window == 0) return;
        using var pool = new Pool();
        Send(window, Sel("setIgnoresMouseEvents:"), 1);
        Send(window, Sel("setHidesOnDeactivate:"), 0);
        Send(window, Sel("setLevel:"), StatusWindowLevel);
        Send(window, Sel("setCollectionBehavior:"), OverlayBehavior);
    }

    /// <summary>
    /// 그릴 수 있는 디스플레이가 있는지. 디스플레이가 모두 잠들어 있으면 없다
    /// (이때는 화면 갱신 타이머(CVDisplayLink)를 만들 수 없어 화면 기술이 시작하지 못한다).
    /// </summary>
    public static bool HasActiveDisplay()
    {
        uint count = 0;
        unsafe { return CGGetActiveDisplayList(0, null, &count) == 0 && count > 0; }
    }

    [LibraryImport(CG)]
    private static unsafe partial int CGGetActiveDisplayList(uint max, uint* displays, uint* count);

    /// <summary>
    /// 키보드 포커스가 있는 창의 화면 (NSScreen.mainScreen). 왼쪽 아래가 원점인 포인트 좌표: (x, y, 너비, 높이).
    /// </summary>
    public static (double X, double Y, double Width, double Height)? FocusedScreen()
    {
        using var pool = new Pool();
        var screen = Send(Class("NSScreen"), Sel("mainScreen"));
        if (screen == 0) return null;
        var frame = RuntimeInformation.ProcessArchitecture == Architecture.Arm64
            ? Frame(screen, Sel("frame"))
            : FrameStret(screen, Sel("frame"));
        return (frame.X, frame.Y, frame.Width, frame.Height);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public double X, Y, Width, Height;
    }

    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial Rect Frame(nint receiver, nint selector);

    private static Rect FrameStret(nint receiver, nint selector)
    {
        Rect rect;
        unsafe { FrameStret(&rect, receiver, selector); }
        return rect;
    }

    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend_stret")]
    private static unsafe partial void FrameStret(Rect* result, nint receiver, nint selector);
}
