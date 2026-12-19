using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Carrij.Ui;

public interface IOverlayPlatform
{
    /// <summary>
    /// 창이 활성화되지 않고 클릭을 통과시키도록 설정한다. 처음 보이기 전(생성자)과 보일 때마다 부른다
    /// (Windows의 Avalonia는 창을 보일 때마다 확장 스타일을 다시 계산하므로 여러 번 불려도 되게 만든다).
    /// </summary>
    void ConfigureWindow(Window window);
    Screen? PickScreen(Screens screens);
}

public partial class OverlayWindow : Window, IOverlayView
{
    private static readonly IBrush Ribbon = Brush.Parse("#C83A32");
    private static readonly IBrush Amber = Brush.Parse("#94600F");
    private static readonly IBrush Forest = Brush.Parse("#246A40");
    private static readonly IBrush Cobalt = Brush.Parse("#2457A6");
    private static readonly IBrush Crimson = Brush.Parse("#A8261E");
    private static readonly IBrush Muted = Brush.Parse("#6E6354");
    private static readonly IBrush TickOff = Brush.Parse("#D8CEBC");
    private static readonly IBrush InkStroke = Brush.Parse("#5E5447");

    /// <summary>"써 내려가는" 잉크 줄의 단어 길이.</summary>
    private static readonly double[] WordWidths = [14, 8, 18, 10, 6];

    private const int TickCount = 18;
    private int _litTicks;

    private readonly IOverlayPlatform? _platform;
    private Screen? _screen;
    private int _animation;

    public OverlayWindow() : this(null) { }

    public OverlayWindow(IOverlayPlatform? platform)
    {
        _platform = platform;
        InitializeComponent();
        for (int i = 0; i < TickCount; i++)
        {
            LevelTicks.Children.Add(new Rectangle
            {
                Width = 2,
                Height = i % 5 == 0 ? 13 : 7,
                RadiusX = 0.5,
                RadiusY = 0.5,
                Margin = new Thickness(0, 0, i == TickCount - 1 ? 0 : 3, 0),
                VerticalAlignment = VerticalAlignment.Bottom,
                Fill = TickOff,
            });
        }
        for (int i = 0; i < WordWidths.Length; i++)
        {
            Writing.Children.Add(new Rectangle
            {
                Width = WordWidths[i],
                Height = 2.5,
                RadiusX = 1,
                RadiusY = 1,
                Margin = new Thickness(0, 0, i == WordWidths.Length - 1 ? 0 : 5, 0),
                Fill = InkStroke,
                RenderTransformOrigin = new RelativePoint(0, 0.5, RelativeUnit.Relative),
                RenderTransform = new ScaleTransform(0, 1),
            });
        }
        SizeChanged += (_, _) => ScheduleReposition();
        ScalingChanged += (_, _) => ScheduleReposition();
        _platform?.ConfigureWindow(this);
        Opened += (_, _) => _platform?.ConfigureWindow(this);
    }

    void IOverlayView.Show(OverlayLook look)
    {
        Dot.Fill = look.Kind switch
        {
            OverlayKind.Recording => Ribbon,
            OverlayKind.Working => Amber,
            OverlayKind.Success => Forest,
            OverlayKind.Info => Cobalt,
            OverlayKind.Warning => Amber,
            OverlayKind.Error => Crimson,
            _ => Muted,
        };
        bool writing = look.Glyph == OverlayGlyph.Writing;
        bool check = look.Glyph == OverlayGlyph.Check;
        Message.Text = look.Message;
        Message.IsVisible = !string.IsNullOrEmpty(look.Message);
        Dot.IsVisible = !(writing || check);
        Writing.IsVisible = writing;
        Check.IsVisible = check;
        Detail.Text = look.Detail ?? "";
        Detail.IsVisible = !string.IsNullOrEmpty(look.Detail);
        LevelTicks.IsVisible = look.ShowLevel;
        Respace();
        if (!look.ShowLevel) LightTicks(0);

        if (!IsVisible)
        {
            _screen = _platform?.PickScreen(Screens) ?? Screens.Primary;
            Show();
            Reposition();
        }
        ScheduleReposition();
        Animate(look.Breathing, writing, check);
    }

    public void SetDetail(string detail)
    {
        Detail.Text = detail;
        Detail.IsVisible = !string.IsNullOrEmpty(detail);
        Respace();
    }

    /// <summary>보이는 요소 사이에만 간격을 둔다 (첫 요소 앞에는 두지 않음).</summary>
    private void Respace()
    {
        bool first = true;
        foreach (var child in Row.Children)
        {
            if (!child.IsVisible) continue;
            double gap = child == Message ? 10 : 12;
            child.Margin = new Thickness(first ? 0 : gap, 0, 0, 0);
            first = false;
        }
    }

    private void Animate(bool breathe, bool writing, bool check)
    {
        int animation = ++_animation;
        Dot.Opacity = 1;
        if (!breathe && !writing && !check) return;
        long start = Stopwatch.GetTimestamp();
        DrawFrame(default);

        void DrawFrame(TimeSpan _)
        {
            if (animation != _animation || !IsVisible) return;
            double t = Stopwatch.GetElapsedTime(start).TotalSeconds;
            if (breathe)
            {
                double phase = 1 - Math.Abs(t % 1.8 / 0.9 - 1);
                Dot.Opacity = 1 - 0.65 * Math.Sin(phase * Math.PI / 2);
            }
            if (writing)
            {
                double cycle = t % 2;
                for (int i = 0; i < Writing.Children.Count; i++)
                {
                    var scale = (ScaleTransform)Writing.Children[i].RenderTransform!;
                    double progress = (cycle - (0.1 + i * 0.22)) / 0.18;
                    scale.ScaleX = cycle < 1.75 ? EaseOut(progress) : (2 - cycle) / 0.25;
                }
            }
            if (check) Check.StrokeDashOffset = 10 * (1 - EaseOut(t / 0.28));
            if (breathe || writing || t < 0.28) RequestAnimationFrame(DrawFrame);
        }

        static double EaseOut(double progress)
        {
            double remaining = 1 - Math.Clamp(progress, 0, 1);
            return 1 - remaining * remaining;
        }
    }

    /// <param name="level">0~1</param>
    public void SetLevel(float level)
    {
        LightTicks((int)Math.Round(Math.Clamp(level, 0, 1) * TickCount));
    }

    private void LightTicks(int lit)
    {
        if (lit == _litTicks) return;
        for (int i = Math.Min(lit, _litTicks); i < Math.Max(lit, _litTicks); i++)
            ((Rectangle)LevelTicks.Children[i]).Fill = i < lit ? Ribbon : TickOff;
        _litTicks = lit;
    }

    void IOverlayView.Hide()
    {
        Hide();
        _animation++;
    }

    private void ScheduleReposition() => Dispatcher.UIThread.Post(Reposition, DispatcherPriority.Loaded);

    private void Reposition()
    {
        if (!IsVisible || _screen is null) return;
        var work = _screen.WorkingArea;
        double scale = _screen.Scaling;
        var size = PixelSize.FromSize(ClientSize, scale);
        Position = new PixelPoint(work.X + (work.Width - size.Width) / 2,
            work.Bottom - size.Height - (int)(40 * scale));
    }
}
