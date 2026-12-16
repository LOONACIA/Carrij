using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Voxt.Native;

namespace Voxt.UI;

internal enum OverlayKind { Recording, Working, Success, Info, Warning, Error }

/// <summary>
/// 포커스된 창이 있는 모니터의 하단 중앙에 뜨는 상태 표시. 포커스를 뺏지 않고 클릭도 아래 창으로 통과시킨다.
/// 문구 없이 부르면 그림으로 보인다: 녹음은 숨 쉬는 빨간 점, 변환은 써 내려가는 잉크 줄, 성공은 빨간 펜 체크.
/// </summary>
internal partial class OverlayWindow : Window
{
    // 종이 위 잉크 색 (설정 창의 밝은 종이 색과 같음, UI/Paper.cs)
    private static readonly Brush Red = Frozen(Paper.RibbonRed.R, Paper.RibbonRed.G, Paper.RibbonRed.B);
    private static readonly Brush Amber = Frozen(0xB0, 0x74, 0x1C);
    private static readonly Brush Green = Frozen(0x2E, 0x7A, 0x4C);
    private static readonly Brush Blue = Frozen(0x2F, 0x5D, 0x8A);
    private static readonly Brush Gray = Frozen(0x9C, 0x91, 0x80);
    private static readonly Brush TickOff = Frozen(0xDE, 0xD4, 0xC1);
    private static readonly Brush InkSoft = Frozen(0x6B, 0x61, 0x53);

    /// <summary>"써 내려가는" 잉크 줄의 단어 길이.</summary>
    private static readonly double[] WordWidths = [14, 8, 18, 10, 6];

    private const int TickCount = 18;
    private int _litTicks;

    private readonly DispatcherTimer _hideTimer = new();
    private IntPtr _hwnd;
    private IntPtr _monitor;

    public OverlayWindow()
    {
        InitializeComponent();
        for (int i = 0; i < TickCount; i++)
        {
            LevelTicks.Children.Add(new System.Windows.Shapes.Rectangle
            {
                Width = 2,
                Height = i % 5 == 0 ? 12 : 7,
                Margin = new Thickness(0, 0, 3, 0),
                VerticalAlignment = VerticalAlignment.Bottom,
                Fill = TickOff,
            });
        }
        foreach (double width in WordWidths)
        {
            Writing.Children.Add(new Rectangle
            {
                Width = width,
                Height = 2.5,
                RadiusX = 1.2,
                RadiusY = 1.2,
                Margin = new Thickness(0, 0, 5, 0),
                Fill = InkSoft,
                RenderTransformOrigin = new Point(0, 0.5),
                RenderTransform = new ScaleTransform(0, 1),
            });
        }
        _hideTimer.Tick += (_, _) =>
        {
            HideNow();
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
        bool pictureOnly = string.IsNullOrEmpty(message);
        bool writing = pictureOnly && kind == OverlayKind.Working;
        bool check = pictureOnly && kind == OverlayKind.Success;
        Message.Text = message;
        Message.Visibility = pictureOnly ? Visibility.Collapsed : Visibility.Visible;
        Dot.Visibility = writing || check ? Visibility.Collapsed : Visibility.Visible;
        Writing.Visibility = writing ? Visibility.Visible : Visibility.Collapsed;
        Check.Visibility = check ? Visibility.Visible : Visibility.Collapsed;
        Detail.Text = detail ?? "";
        Detail.Visibility = string.IsNullOrEmpty(detail) ? Visibility.Collapsed : Visibility.Visible;
        LevelTicks.Visibility = kind == OverlayKind.Recording ? Visibility.Visible : Visibility.Collapsed;
        Animate(kind == OverlayKind.Recording, writing, check);
        Respace();
        if (kind != OverlayKind.Recording) LightTicks(0);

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
        Respace();
    }

    /// <summary>보이는 요소 사이에만 간격을 둔다 (첫 요소 앞에는 두지 않음).</summary>
    private void Respace()
    {
        bool first = true;
        foreach (FrameworkElement child in ((System.Windows.Controls.Panel)Panel.Child).Children)
        {
            if (child.Visibility != Visibility.Visible) continue;
            double gap = child == Message ? 10 : 12;
            child.Margin = new Thickness(first ? 0 : gap, 0, 0, 0);
            first = false;
        }
    }

    private void Animate(bool breathe, bool writing, bool check)
    {
        // 녹음: 빨간 점이 천천히 숨 쉰다
        Dot.BeginAnimation(OpacityProperty, breathe
            ? new DoubleAnimation(1, 0.3, TimeSpan.FromSeconds(0.9)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() }
            : null);

        // 변환: 단어 길이의 잉크 줄이 왼쪽부터 하나씩 그어지고, 다 쓰면 지우고 다시 쓴다
        var cycle = TimeSpan.FromSeconds(2.0);
        for (int i = 0; i < Writing.Children.Count; i++)
        {
            var scale = (ScaleTransform)((Rectangle)Writing.Children[i]).RenderTransform;
            if (!writing)
            {
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                continue;
            }
            double start = 0.1 + i * 0.22;
            var frames = new DoubleAnimationUsingKeyFrames { Duration = cycle, RepeatBehavior = RepeatBehavior.Forever };
            frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(start))));
            frames.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(start + 0.18)), new QuadraticEase()));
            frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.75))));
            frames.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(cycle)));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, frames);
        }

        // 성공: 체크를 한 번에 긋는다
        Check.BeginAnimation(Shape.StrokeDashOffsetProperty, check
            ? new DoubleAnimation(10, 0, TimeSpan.FromSeconds(0.28)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } }
            : null);
    }

    /// <param name="level">0~1</param>
    public void SetLevel(float level)
    {
        if (LevelTicks.Visibility != Visibility.Visible) return;
        LightTicks((int)Math.Round(Math.Clamp(level, 0, 1) * TickCount));
    }

    private void LightTicks(int lit)
    {
        if (lit == _litTicks) return;
        for (int i = Math.Min(lit, _litTicks); i < Math.Max(lit, _litTicks); i++)
            ((System.Windows.Shapes.Rectangle)LevelTicks.Children[i]).Fill = i < lit ? Red : TickOff;
        _litTicks = lit;
    }

    public void HideNow()
    {
        _hideTimer.Stop();
        Hide();
        Animate(false, false, false);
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
