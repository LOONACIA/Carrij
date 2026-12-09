using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Voxt.Native;

namespace Voxt.UI;

internal enum OverlayKind { Recording, Working, Success, Info, Warning, Error }

/// <summary>
/// 포커스된 창이 있는 모니터의 하단 중앙에 뜨는 상태 표시. 포커스를 뺏지 않고 클릭도 아래 창으로 통과시킨다.
/// </summary>
internal partial class OverlayWindow : Window
{
    private static readonly Brush Red = Frozen(0xE5, 0x48, 0x4D);
    private static readonly Brush Amber = Frozen(0xF5, 0xA5, 0x24);
    private static readonly Brush Green = Frozen(0x3D, 0xBF, 0x6E);
    private static readonly Brush Blue = Frozen(0x4C, 0x8D, 0xF6);
    private static readonly Brush Gray = Frozen(0x9A, 0x9A, 0x9A);

    private readonly DispatcherTimer _hideTimer = new();
    private IntPtr _hwnd;
    private IntPtr _monitor;

    public OverlayWindow()
    {
        InitializeComponent();
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            Hide();
        };
        // 창 크기 반영이 끝난 뒤 자리를 맞춘다
        SizeChanged += (_, _) => Dispatcher.BeginInvoke(Reposition, DispatcherPriority.Loaded);
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Reposition, DispatcherPriority.Loaded);
        // 숨긴 상태로 핸들을 미리 만들어 확장 스타일을 첫 표시 전에 적용한다
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        long style = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
        style |= Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TRANSPARENT;
        Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, new IntPtr(style));
    }

    /// <param name="autoHide">null이면 다음 상태가 올 때까지 계속 보인다.</param>
    public void ShowStatus(OverlayKind kind, string message, string? detail = null, TimeSpan? autoHide = null)
    {
        Dot.Fill = kind switch
        {
            OverlayKind.Recording => Red,
            OverlayKind.Working => Amber,
            OverlayKind.Success => Green,
            OverlayKind.Info => Blue,
            OverlayKind.Warning => Amber,
            OverlayKind.Error => Red,
            _ => Gray,
        };
        Message.Text = message;
        Detail.Text = detail ?? "";
        Detail.Visibility = string.IsNullOrEmpty(detail) ? Visibility.Collapsed : Visibility.Visible;
        LevelBox.Visibility = kind == OverlayKind.Recording ? Visibility.Visible : Visibility.Collapsed;
        if (kind != OverlayKind.Recording) LevelBar.Width = 0;

        _hideTimer.Stop();
        if (autoHide is { } delay)
        {
            _hideTimer.Interval = delay;
            _hideTimer.Start();
        }

        if (!IsVisible)
        {
            // 새로 뜰 때만 모니터를 정한다 (표시 중에는 자리를 옮기지 않음)
            _monitor = PickMonitor();
            Show();
            Reposition(); // 다음 프레임 전에 자리를 잡아 엉뚱한 위치에 깜빡이지 않게
        }
        Dispatcher.BeginInvoke(Reposition, DispatcherPriority.Loaded);
    }

    public void SetDetail(string detail)
    {
        Detail.Text = detail;
        Detail.Visibility = string.IsNullOrEmpty(detail) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <param name="level">0~1</param>
    public void SetLevel(float level)
    {
        if (LevelBox.Visibility != Visibility.Visible) return;
        LevelBar.Width = Math.Clamp(level, 0, 1) * LevelBox.ActualWidth;
    }

    public void HideNow()
    {
        _hideTimer.Stop();
        Hide();
    }

    private static IntPtr PickMonitor()
    {
        IntPtr foreground = Win32.GetForegroundWindow();
        if (foreground != 0) return Win32.MonitorFromWindow(foreground, Win32.MONITOR_DEFAULTTONEAREST);
        Win32.GetCursorPos(out var pt);
        return Win32.MonitorFromPoint(pt, Win32.MONITOR_DEFAULTTONEAREST);
    }

    /// <summary>물리 픽셀 기준으로 작업 영역 하단 중앙에 둔다. 다른 DPI 모니터로 옮겨지면 DpiChanged 뒤에 다시 맞춘다.</summary>
    private void Reposition()
    {
        if (!IsVisible || _hwnd == 0 || _monitor == 0) return;
        var info = new Win32.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(_monitor, ref info) || !Win32.GetWindowRect(_hwnd, out var rect)) return;
        double scale = Win32.GetDpiForMonitor(_monitor, 0, out uint dpiX, out _) == 0 ? dpiX / 96.0 : 1.0;
        var work = info.rcWork;
        int x = work.Left + (work.Width - rect.Width) / 2;
        int y = work.Bottom - rect.Height - (int)(40 * scale);
        Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, x, y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
    }

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
