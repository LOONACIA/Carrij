using System.Runtime.InteropServices;
using Avalonia.Threading;
using static Carrij.WinApp.NativeMethods;

namespace Carrij.WinApp;

/// <summary>
/// 알림 영역(트레이) 아이콘. Shell_NotifyIcon을 직접 쓴다 (Avalonia TrayIcon에는 풍선 알림이 없어서).
/// 아이콘을 누르면 운영체제 기본 메뉴(설정·종료), 두 번 누르면 설정 창, 마우스를 올리면 지금 상태, 알림은 풍선으로(누르면 설정 창).
/// 키보드(Win+B → 화살표 → Enter·Space·메뉴 키)로도 메뉴가 열린다. UI 스레드에서 만들고 없앤다.
/// </summary>
internal sealed class NotifyAreaIcon : ITrayStatus, IDisposable
{
    private const string ClassName = "carrij-notify-area";
    private const uint CallbackMessage = WM_APP + 1;
    private const uint IconId = 1;
    private static readonly UIntPtr ClickTimer = 1;
    private const int CommandSettings = 1, CommandExit = 2;

    private readonly Action _showSettings;
    private readonly Action _exit;
    private readonly WndProc _wndProc; // 네이티브가 부르는 동안 GC되지 않게 붙잡는다
    private readonly uint _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private readonly IntPtr _instance = GetModuleHandle(null);
    private readonly IntPtr _window;
    private readonly IntPtr _icon;
    private string _tip = "Carrij";
    private int _clickX, _clickY;
    private bool _menuOpen;
    private long _menuClosedAt;
    private bool _disposed;

    public NotifyAreaIcon(string iconPath, Action showSettings, Action exit)
    {
        _showSettings = showSettings;
        _exit = exit;
        _wndProc = WindowProc;
        var wc = new WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = _instance,
            lpszClassName = ClassName,
        };
        if (RegisterClassEx(ref wc) == 0) throw new System.ComponentModel.Win32Exception();
        // 보이지 않는 최상위 창: 알림 영역 메시지와 메뉴의 주인 (메시지 전용 창은 메뉴를 띄우는 주인으로 쓰기 어렵다)
        _window = CreateWindowEx(0, ClassName, "Carrij", 0, 0, 0, 0, 0, 0, 0, _instance, 0);
        if (_window == 0) throw new System.ComponentModel.Win32Exception();
        _icon = LoadImage(0, iconPath, IMAGE_ICON, GetSystemMetrics(SM_CXSMICON), GetSystemMetrics(SM_CYSMICON), LR_LOADFROMFILE);
        if (_icon == 0) Log.Warn($"트레이 아이콘 그림을 읽지 못함: {iconPath}");
        Add();
    }

    public void SetStatus(string status) => Dispatcher.UIThread.Post(() =>
    {
        var text = $"Carrij · {status}";
        _tip = text.Length > 127 ? text[..127] : text;
        if (_disposed) return;
        var data = Data(NIF_TIP | NIF_SHOWTIP);
        Shell_NotifyIcon(NIM_MODIFY, ref data);
    });

    /// <summary>풍선 알림 (포커스를 가져가지 않는다). 누르면 설정 창.</summary>
    public void ShowNotice(string title, string text) => Dispatcher.UIThread.Post(() =>
    {
        if (_disposed) return;
        var data = Data(NIF_INFO | NIF_TIP | NIF_SHOWTIP);
        data.szInfoTitle = title.Length > 63 ? title[..63] : title;
        data.szInfo = text.Length > 255 ? text[..255] : text;
        Shell_NotifyIcon(NIM_MODIFY, ref data);
    });

    private NOTIFYICONDATA Data(uint flags) => new()
    {
        cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
        hWnd = _window,
        uID = IconId,
        uFlags = flags,
        uCallbackMessage = CallbackMessage,
        hIcon = _icon,
        szTip = _tip,
        szInfo = "",
        szInfoTitle = "",
    };

    private void Add()
    {
        var data = Data(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        if (!Shell_NotifyIcon(NIM_ADD, ref data)) Log.Warn("트레이 아이콘을 더하지 못함 (작업 표시줄이 아직 없을 수 있다)");
        data.uVersion = NOTIFYICON_VERSION_4;
        Shell_NotifyIcon(NIM_SETVERSION, ref data);
    }

    private IntPtr WindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (msg == CallbackMessage)
            {
                // 버전 4: lParam 아래 16비트가 사건, wParam이 메뉴를 띄울 화면 좌표
                int x = (short)(wParam.ToInt64() & 0xFFFF), y = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
                switch ((int)(lParam.ToInt64() & 0xFFFF))
                {
                    case NIN_SELECT:
                        // 메뉴를 닫으려고 아이콘을 누른 것이면 다시 열지 않는다 (누른 때로 판단: 메뉴는 기다렸다가 뜬다)
                        if (_menuOpen || Environment.TickCount64 - _menuClosedAt < 300) break;
                        // 두 번 누르기를 기다렸다가 메뉴 (메뉴가 먼저 뜨면 두 번째 누르기를 메뉴가 먹는다)
                        (_clickX, _clickY) = (x, y);
                        SetTimer(hWnd, ClickTimer, GetDoubleClickTime(), 0);
                        break;
                    case WM_LBUTTONDBLCLK:
                        KillTimer(hWnd, ClickTimer);
                        Dispatcher.UIThread.Post(_showSettings);
                        break;
                    case NIN_KEYSELECT:
                    case WM_CONTEXTMENU:
                        KillTimer(hWnd, ClickTimer);
                        ShowMenu(x, y);
                        break;
                    case NIN_BALLOONUSERCLICK:
                        Dispatcher.UIThread.Post(_showSettings);
                        break;
                }
                return 0;
            }
            if (msg == WM_TIMER && wParam == (IntPtr)(long)(ulong)ClickTimer)
            {
                KillTimer(hWnd, ClickTimer);
                ShowMenu(_clickX, _clickY);
                return 0;
            }
            if (_taskbarCreated != 0 && msg == _taskbarCreated && !_disposed) Add(); // 탐색기가 다시 시작되면 아이콘을 다시 단다
        }
        catch (Exception ex)
        {
            Log.Error("트레이 메시지 처리 실패", ex);
        }
        return DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private void ShowMenu(int x, int y)
    {
        // Enter는 NIN_KEYSELECT를 두 번 보낸다: 메뉴가 떠 있는 동안이나 막 닫힌 뒤에는 다시 열지 않는다
        if (_menuOpen || Environment.TickCount64 - _menuClosedAt < 300) return;
        _menuOpen = true;
        IntPtr menu = CreatePopupMenu();
        try
        {
            AppendMenu(menu, MF_STRING, CommandSettings, UiText.Current.Settings);
            AppendMenu(menu, MF_SEPARATOR, 0, null);
            AppendMenu(menu, MF_STRING, CommandExit, UiText.Current.Exit);
            // 메뉴 바깥을 누르면 닫히게 하려면 메뉴를 띄우기 전에 주인 창이 앞에 와야 한다 (Shell_NotifyIcon 문서)
            SetForegroundWindow(_window);
            int command = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON | TPM_BOTTOMALIGN, x, y, _window, 0);
            PostMessage(_window, WM_NULL, 0, 0);
            if (command == CommandSettings) Dispatcher.UIThread.Post(_showSettings);
            else if (command == CommandExit) Dispatcher.UIThread.Post(_exit);
        }
        finally
        {
            DestroyMenu(menu);
            _menuOpen = false;
            _menuClosedAt = Environment.TickCount64;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var data = Data(0);
        Shell_NotifyIcon(NIM_DELETE, ref data);
        DestroyWindow(_window);
        UnregisterClass(ClassName, _instance);
        GC.KeepAlive(_wndProc);
        if (_icon != 0) DestroyIcon(_icon);
    }
}
