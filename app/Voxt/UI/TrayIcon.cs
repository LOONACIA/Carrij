using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace Voxt.UI;

internal enum TrayState { Idle, Recording, Working, Loading, Error }

/// <summary>트레이 아이콘과 그 메뉴(UI/TrayFlyout: 설정·종료). 아이콘 색: 대기(회색) / 녹음(빨강) / 변환(주황) / 로딩(파랑) / 오류(진한 빨강 + 느낌표).</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon = new();
    private readonly TrayFlyout _flyout;
    private readonly Dictionary<TrayState, Icon> _icons = [];
    private readonly List<IntPtr> _iconHandles = [];

    public event Action? ExitRequested;
    public event Action? SettingsRequested;

    public TrayIcon()
    {
        foreach (var state in Enum.GetValues<TrayState>()) _icons[state] = CreateIcon(state);

        _flyout = new TrayFlyout(this);
        // 누르면(왼쪽·오른쪽 모두) 종이 메뉴. 열려 있으면 닫는다: 아이콘을 누르는 순간 메뉴가 먼저 비활성화돼 닫히므로
        // 막 닫힌 직후의 클릭은 다시 열지 않는다
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button is not (Forms.MouseButtons.Left or Forms.MouseButtons.Right)) return;
            if (_flyout.IsOpen) _flyout.Dismiss();
            else if (Environment.TickCount64 - _flyout.HiddenAt > 300) _flyout.Open(Forms.Cursor.Position);
        };
        // 두 번 누르면 예전처럼 설정 창 (첫 클릭이 연 메뉴는 닫는다)
        _icon.DoubleClick += (_, _) =>
        {
            _flyout.Dismiss();
            SettingsRequested?.Invoke();
        };
        // 알림(새 버전 등)을 누르면 설정 창
        _icon.BalloonTipClicked += (_, _) => SettingsRequested?.Invoke();
        _icon.Icon = _icons[TrayState.Loading];
        _icon.Text = "voxt";
        _icon.Visible = true;
    }

    public void SetState(TrayState state, string status)
    {
        _icon.Icon = _icons[state];
        var text = $"voxt · {status}";
        _icon.Text = text.Length > 127 ? text[..127] : text; // 지금 상태는 아이콘 색과 마우스를 올렸을 때의 글자로
    }

    /// <summary>Windows 알림으로 잠깐 알린다 (포커스를 가져가지 않는다). 누르면 설정 창.</summary>
    public void ShowNotice(string title, string text) => _icon.ShowBalloonTip(8000, title, text, Forms.ToolTipIcon.None);

    // 메뉴에서 고른 것을 알린다
    internal void RaiseExit() => ExitRequested?.Invoke();
    internal void RaiseSettings() => SettingsRequested?.Invoke();

    /// <summary>설정 창 아이콘 (대기 상태 아이콘).</summary>
    public BitmapSource CreateWindowIcon() =>
        Imaging.CreateBitmapSourceFromHIcon(_icons[TrayState.Idle].Handle, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());

    public static string LanguageName(string code) => code.ToLowerInvariant() switch
    {
        "auto" => "자동",
        "ko" => "한국어",
        "en" => "English",
        _ => code,
    };

    /// <summary>받아쓰기 방식(transcript_mode)의 화면 이름. 설정 창의 선택지와 같은 말.</summary>
    public static string ModeName(string mode) => mode.ToLowerInvariant() switch
    {
        "clean" => "정리",
        "verbatim" => "그대로",
        _ => mode,
    };

    /// <summary>
    /// 타자기 키 모양: 아이보리 키 면에 잉크 테. 상태는 테 색과 가운데 표시로 구분한다.
    /// 대기: 잉크 테 + 세리프 "v" · 녹음: 빨간 테 + 빨간 점 · 변환: 황토 테 + 점 세 개 · 로딩: 연한 테 + 연한 "v" · 오류: 빨간 테 + "!"
    /// </summary>
    private Icon CreateIcon(TrayState state)
    {
        using var bmp = DrawKey(state, 32);
        IntPtr handle = bmp.GetHicon();
        _iconHandles.Add(handle);
        return Icon.FromHandle(handle);
    }

    /// <summary>
    /// 타자기 키 아이콘을 <paramref name="size"/> 픽셀로 그린다 (32px 기준 좌표를 늘림).
    /// 트레이와, exe·설치 파일 아이콘(<c>voxt.ico</c>, <c>tools/preview.cs icon</c>로 만듦)이 같은 그림을 쓴다.
    /// </summary>
    internal static Bitmap DrawKey(TrayState state, int size)
    {
        var ink = Color.FromArgb(0x2E, 0x29, 0x23);
        var red = Color.FromArgb(Paper.RibbonRed.R, Paper.RibbonRed.G, Paper.RibbonRed.B);
        var amber = Color.FromArgb(0xB0, 0x74, 0x1C);
        var faint = Color.FromArgb(0x9C, 0x91, 0x80);
        var ring = state switch
        {
            TrayState.Recording or TrayState.Error => red,
            TrayState.Working => amber,
            TrayState.Loading => faint,
            _ => ink,
        };
        var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.ScaleTransform(size / 32f, size / 32f);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            g.Clear(Color.Transparent);
            using (var ringBrush = new SolidBrush(ring)) g.FillEllipse(ringBrush, 0.5f, 0.5f, 31, 31);
            using (var face = new SolidBrush(Color.FromArgb(0xFB, 0xF8, 0xF1))) g.FillEllipse(face, 4.5f, 4.5f, 23, 23);

            switch (state)
            {
                case TrayState.Recording:
                    using (var dot = new SolidBrush(red)) g.FillEllipse(dot, 10, 10, 12, 12);
                    break;
                case TrayState.Working:
                    using (var dots = new SolidBrush(amber))
                    {
                        for (int i = 0; i < 3; i++) g.FillEllipse(dots, 8.5f + i * 5.5f, 14, 4, 4);
                    }
                    break;
                case TrayState.Error:
                    using (var mark = new SolidBrush(red))
                    {
                        g.FillRectangle(mark, 14.5f, 8, 3, 10);
                        g.FillEllipse(mark, 14, 20, 4, 4);
                    }
                    break;
                default:
                    DrawLetter(g, "v", state == TrayState.Loading ? faint : ink);
                    break;
            }
        }
        return bmp;
    }

    private static void DrawLetter(Graphics g, string letter, Color color)
    {
        using var font = new Font("Georgia", 17f, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color);
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(letter, font, brush, new RectangleF(0, -2, 32, 32), format);
    }

    private static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _flyout.Close();
        foreach (var icon in _icons.Values) icon.Dispose();
        foreach (var handle in _iconHandles) DestroyIcon(handle);
    }
}
