using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using Forms = System.Windows.Forms;

namespace Voxt.UI;

/// <summary>
/// 트레이 아이콘을 누르면 뜨는 종이 메뉴 (설정·종료). 고르면 <see cref="TrayIcon"/>의 이벤트로 알린다.
/// 다른 곳을 누르거나(창이 비활성화) Esc를 누르면 닫힌다. 한 번 만들어 두고 숨겼다 보였다 한다.
/// </summary>
internal sealed partial class TrayFlyout : Window
{
    private readonly TrayIcon _tray;
    private System.Drawing.Point? _anchor; // Open()으로 열었을 때만 작업 표시줄 쪽에 붙인다
    private bool _open;

    /// <summary>마지막으로 닫힌 때 (트레이 아이콘을 눌러 닫힌 직후 그 클릭이 다시 여는 것을 막는다).</summary>
    public long HiddenAt { get; private set; }

    public TrayFlyout(TrayIcon tray)
    {
        _tray = tray;
        InitializeComponent();

        SettingsButton.Click += (_, _) => Run(_tray.RaiseSettings);
        ExitButton.Click += (_, _) => Run(_tray.RaiseExit);

        Deactivated += (_, _) => Dismiss();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Dismiss();
        };
        // DPI가 다른 모니터로 옮겨 크기가 달라지면 작업 표시줄 쪽 가장자리에 다시 붙인다
        SizeChanged += (_, _) => { if (IsVisible) Place(); };
    }

    /// <summary><paramref name="anchor"/>(화면 픽셀, 보통 누른 자리) 가까이 작업 표시줄 위에 연다.</summary>
    public void Open(System.Drawing.Point anchor)
    {
        _anchor = anchor;
        bool dark = Paper.SystemIsDark();
        Paper.Apply(Resources, dark);
        ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;

        _open = true;
        // 나타나는 애니메이션의 시작 값을 보이기 전에 둔다 (애니메이션은 다음 프레임부터 값을 바꾼다)
        bool animate = SystemParameters.ClientAreaAnimation;
        Card.Opacity = animate ? 0 : 1;
        Slide.Y = animate ? 8 : 0;
        if (animate)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            Slide.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
                new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
            Card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(100)));
        }

        Opacity = 0; // 지난번 자리에서 비치지 않게: 옮긴 뒤에 보인다
        Show();
        UpdateLayout();
        Place();
        Opacity = 1;
        SetForegroundWindow(new WindowInteropHelper(this).Handle);
        Activate();
        // 키보드로 열어도 바로 위아래 화살표·Enter로 고를 수 있게
        Dispatcher.BeginInvoke(() => SettingsButton.Focus());
    }

    /// <summary>열려 있는지. 닫을 때 창은 투명하게 한 번 그린 뒤 조금 늦게 숨으므로 IsVisible 대신 이것을 본다.</summary>
    public bool IsOpen => _open;

    /// <summary>
    /// 닫는다. 투명한 창은 숨기기 직전의 그림을 운영체제가 들고 있다가 다시 보일 때 그것부터 띄운다:
    /// 바로 숨기면 다음에 열 때 지난번 메뉴가 한 번 비친 뒤 새로 나타나 두 번 뜨는 것처럼 보였다.
    /// 그래서 투명하게 몇 프레임 그린 뒤 숨긴다 (그동안 다시 열면 숨기지 않는다).
    /// </summary>
    public void Dismiss()
    {
        if (!_open) return;
        _open = false;
        HiddenAt = Environment.TickCount64;
        Opacity = 0;
        int frames = 0;
        EventHandler? hide = null;
        hide = (_, _) =>
        {
            if (++frames < 3) return;
            System.Windows.Media.CompositionTarget.Rendering -= hide;
            if (!_open) Hide();
        };
        System.Windows.Media.CompositionTarget.Rendering += hide;
    }

    private void Run(Action action)
    {
        Dismiss();
        action();
    }

    /// <summary>
    /// 작업 표시줄에서 눌렀으면 작업 표시줄 쪽 가장자리에 붙인다: 아래(기본)·위·왼쪽·오른쪽 작업 표시줄과 자동 숨김을 다 따진다.
    /// 작업 표시줄 밖(숨겨진 아이콘 창 ^ 안)에서 눌렀으면 누른 자리에 연다: Windows 11은 새로 설치한 앱의 아이콘을 그 창에 숨기는데,
    /// 그때도 작업 표시줄에 붙이면 누른 곳에서 한참 떨어진 곳(그 창의 아래)에 떴다.
    /// WPF 좌표 대신 화면 픽셀로 (모니터마다 DPI가 달라도 맞게).
    /// </summary>
    private void Place()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (_anchor is not { } anchor || hwnd == 0 || !GetWindowRect(hwnd, out var rect)) return;
        int w = rect.Right - rect.Left, h = rect.Bottom - rect.Top;
        var screen = Forms.Screen.FromPoint(anchor);
        var work = screen.WorkingArea;
        var bounds = screen.Bounds;

        int x = anchor.X - w / 2, y = anchor.Y - h;
        if (work.Contains(anchor))
        {
            // 누른 자리에 종이 왼쪽 아래 모서리를 둔다 (창 둘레의 그림자 자리만큼 안으로). 위에 공간이 없으면 아래로
            int shadow = (int)Math.Round(Card.Margin.Left * rect.Width() / Math.Max(1, ActualWidth));
            x = anchor.X - shadow;
            y = anchor.Y - h + shadow;
            if (y < work.Top) y = anchor.Y - shadow;
        }
        else if (work.Bottom < bounds.Bottom) y = work.Bottom - h;     // 아래 작업 표시줄
        else if (work.Top > bounds.Top) y = work.Top;                  // 위
        else if (work.Left > bounds.Left) { x = work.Left; y = anchor.Y - h / 2; }   // 왼쪽
        else if (work.Right < bounds.Right) { x = work.Right - w; y = anchor.Y - h / 2; } // 오른쪽

        x = Math.Clamp(x, work.Left, Math.Max(work.Left, work.Right - w));
        y = Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - h));
        SetWindowPos(hwnd, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;

        public readonly int Width() => Right - Left;
    }

    private static readonly nint HWND_TOPMOST = -1;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOACTIVATE = 0x0010;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint hWnd, out RECT rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint hWnd, nint after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint hWnd);
}
