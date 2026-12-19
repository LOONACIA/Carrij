using System.ComponentModel;

namespace Carrij.Native;

/// <summary>
/// 보이지 않는 메시지 전용 창 (부모 HWND_MESSAGE). 클립보드 소유자처럼 창 핸들만 필요한 곳에 쓴다.
/// 시스템 창 클래스 STATIC을 써서 클래스 등록이 필요 없다. 만든 스레드에서 쓰고 없앤다.
/// </summary>
internal sealed class MessageWindow : IDisposable
{
    public IntPtr Handle { get; private set; }

    public MessageWindow(string name)
    {
        Handle = Win32.CreateWindowEx(0, "STATIC", name, 0, 0, 0, 0, 0, Win32.HWND_MESSAGE, 0, Win32.GetModuleHandle(null), 0);
        if (Handle == 0) throw new Win32Exception();
    }

    public void Dispose()
    {
        if (Handle == 0) return;
        Win32.DestroyWindow(Handle);
        Handle = 0;
    }
}
