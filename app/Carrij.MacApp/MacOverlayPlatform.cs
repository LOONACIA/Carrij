using Avalonia.Controls;
using Avalonia.Platform;
using Carrij.Mac;
using Carrij.Ui;

namespace Carrij.MacApp;

/// <summary>오버레이 창의 macOS 부분: 클릭 통과·모든 공간 위, 키보드 포커스가 있는 화면 고르기.</summary>
internal sealed class MacOverlayPlatform : IOverlayPlatform
{
    public void ConfigureWindow(Window window)
    {
        if (window.TryGetPlatformHandle() is IMacOSTopLevelPlatformHandle handle)
            MacWindows.ConfigureOverlay(handle.NSWindow);
        else
            Log.Warn("오버레이 창의 NSWindow를 찾지 못함: 클릭이 통과하지 않을 수 있다");
    }

    public Screen? PickScreen(Screens screens)
    {
        // NSScreen 좌표(포인트, 왼쪽 아래 원점)와 Avalonia 화면(픽셀)은 가로 위치와 너비로 맞춘다
        if (MacWindows.FocusedScreen() is not { } focused) return screens.Primary;
        return screens.All.FirstOrDefault(s =>
                   Math.Abs(s.Bounds.X / s.Scaling - focused.X) < 1 && Math.Abs(s.Bounds.Width / s.Scaling - focused.Width) < 1)
               ?? screens.Primary;
    }
}
