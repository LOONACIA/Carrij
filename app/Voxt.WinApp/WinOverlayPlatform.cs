using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Voxt.Native;
using Voxt.Ui;

namespace Voxt.WinApp;

/// <summary>오버레이 창의 Windows 부분: 활성화하지 않고 클릭을 통과시키는 창, 포커스된 창의 모니터 고르기.</summary>
internal sealed class WinOverlayPlatform : IOverlayPlatform
{
    // 활성화하지 않음, 작업 전환·작업 표시줄에서 빠짐, 클릭 통과. WPF 투명 창은 원래 layered라 WS_EX_TRANSPARENT만으로
    // 클릭이 통과했다. Avalonia 창(DirectComposition, WS_EX_NOREDIRECTIONBITMAP)은 아니라서 WS_EX_LAYERED를 함께 켠다
    private const long Extra = Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TRANSPARENT | NativeMethods.WS_EX_LAYERED;
    private bool _registered;
    private bool _logged;

    public void ConfigureWindow(Window window)
    {
        // Avalonia는 창을 보일 때마다 확장 스타일을 처음부터 다시 계산해 덮어쓴다: 그 계산에 끼어들어 매번 더한다
        if (!_registered)
        {
            _registered = true;
            Win32Properties.AddWindowStylesCallback(window, (style, exStyle) => (style, exStyle | (uint)Extra));
        }
        if (window.TryGetPlatformHandle()?.Handle is not { } hwnd || hwnd == 0)
        {
            Log.Warn("오버레이 창 핸들을 찾지 못함: 포커스를 가져가거나 클릭을 막을 수 있다");
            return;
        }
        // 이미 만든 창(첫 표시 전)에도 바로 적용한다
        long style = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
        if ((style & Extra) != Extra) Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, new IntPtr(style | Extra));
        // 리디렉션 비트맵이 있는(GDI로 합성하는) 창만 layered 투명도를 정해야 보인다. DirectComposition 창에는 부르지 않는다
        bool composition = (style & NativeMethods.WS_EX_NOREDIRECTIONBITMAP) != 0;
        if (!composition) NativeMethods.SetLayeredWindowAttributes(hwnd, 0, 255, NativeMethods.LWA_ALPHA);
        if (!_logged)
        {
            _logged = true;
            Log.Info($"오버레이 창 확장 스타일 0x{style | Extra:X8} ({(composition ? "DirectComposition" : "리디렉션 비트맵")})");
        }
    }

    /// <summary>포커스된 창이 있는 모니터 (없으면 마우스가 있는 모니터). WPF 오버레이와 같은 규칙.</summary>
    public Screen? PickScreen(Screens screens)
    {
        IntPtr foreground = Win32.GetForegroundWindow();
        IntPtr monitor;
        if (foreground != 0) monitor = Win32.MonitorFromWindow(foreground, Win32.MONITOR_DEFAULTTONEAREST);
        else
        {
            Win32.GetCursorPos(out var pt);
            monitor = Win32.MonitorFromPoint(pt, Win32.MONITOR_DEFAULTTONEAREST);
        }
        var info = new Win32.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Win32.MONITORINFO>() };
        if (monitor == 0 || !Win32.GetMonitorInfo(monitor, ref info)) return screens.Primary;
        var r = info.rcMonitor;
        return screens.ScreenFromPoint(new PixelPoint(r.Left + r.Width / 2, r.Top + r.Height / 2)) ?? screens.Primary;
    }
}
