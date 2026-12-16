using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace Voxt.UI;

/// <summary>트레이 아이콘과 그 메뉴(UI/TrayFlyout: 설정·종료).</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon = new();
    private readonly TrayFlyout _flyout;
    private readonly Icon _appIcon;
    private readonly IntPtr _appIconHandle;

    public event Action? ExitRequested;
    public event Action? SettingsRequested;

    public TrayIcon()
    {
        // 아이콘은 상태와 관계없이 하나. 지금 상태는 마우스를 올렸을 때의 글자와 오버레이로 본다
        // 알림 영역이 쓰는 크기(16px × 배율)로 그린다: 큰 그림을 줄이면 흐려진다
        using (var bmp = DrawKey(Forms.SystemInformation.SmallIconSize.Width)) _appIconHandle = bmp.GetHicon();
        _appIcon = Icon.FromHandle(_appIconHandle);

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
        _icon.Icon = _appIcon;
        _icon.Text = "voxt";
        _icon.Visible = true;
    }

    /// <summary>마우스를 올렸을 때 보이는 지금 상태.</summary>
    public void SetStatus(string status)
    {
        var text = $"voxt · {status}";
        _icon.Text = text.Length > 127 ? text[..127] : text;
    }

    /// <summary>Windows 알림으로 잠깐 알린다 (포커스를 가져가지 않는다). 누르면 설정 창.</summary>
    public void ShowNotice(string title, string text) => _icon.ShowBalloonTip(8000, title, text, Forms.ToolTipIcon.None);

    // 메뉴에서 고른 것을 알린다
    internal void RaiseExit() => ExitRequested?.Invoke();
    internal void RaiseSettings() => SettingsRequested?.Invoke();

    /// <summary>설정 창 아이콘 (트레이와 같은 그림).</summary>
    public BitmapSource CreateWindowIcon() =>
        Imaging.CreateBitmapSourceFromHIcon(_appIconHandle, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());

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
    /// 타자기 키 아이콘을 <paramref name="size"/> 픽셀로 그린다 (32px 기준 좌표를 늘림).
    /// 트레이·설정 창과, exe·설치 파일 아이콘(<c>voxt.ico</c>, <c>tools/preview.cs icon</c>로 만듦)이 같은 그림을 쓴다.
    /// </summary>
    internal static Bitmap DrawKey(int size)
    {
        if (size < 32) return DrawSmallKey(size);
        var color = Color.FromArgb(0x2E, 0x29, 0x23);
        var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.ScaleTransform(size / 32f, size / 32f);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.Clear(Color.Transparent);

            // 키 앞면이 아래로 보이도록 종이색 윗면을 올린다. 16px에서 테는 1px, 앞면은 3px.
            using var ink = new SolidBrush(color);
            using var paper = new SolidBrush(Color.FromArgb(0xFB, 0xF8, 0xF1));
            using var key = RoundedRect(new RectangleF(0, 0, 32, 32), 8);
            using var face = RoundedRect(new RectangleF(2, 2, 28, 24), 6);
            g.FillPath(ink, key);
            g.FillPath(paper, face);
            if (size >= 64)
            {
                // 큰 키에는 윗면 안쪽의 얇은 테와 앞면에 비치는 빛을 더한다.
                using var inset = RoundedRect(new RectangleF(3.5f, 3.5f, 25, 21), 4.5f);
                using var rule = new Pen(Color.FromArgb(80, color), 0.5f);
                using var light = new Pen(Color.FromArgb(90, paper.Color), 0.75f);
                g.DrawPath(rule, inset);
                g.DrawLine(light, 8, 28, 24, 28);
            }

            // 말소리의 세 획 뒤에 글이 찍힐 자리를 밑줄 커서로 표시한다.
            using (var wave = new Pen(color, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(wave, 6, 12, 6, 16);
                g.DrawLine(wave, 12, 8, 12, 20);
                g.DrawLine(wave, 18, 12, 18, 14);
            }
            g.FillRectangle(ink, 18, 18, 8, 4);
        }
        return bmp;
    }

    /// <summary>
    /// 트레이 크기(16~24px)의 키. 늘려 그리면 획이 픽셀 사이에 걸쳐 흐려지고 붙어 보이므로,
    /// 획을 정수 픽셀로 맞추고 짧은 셋째 획을 빼서 말소리 두 획과 밑줄 커서만 남긴다.
    /// </summary>
    private static Bitmap DrawSmallKey(int size)
    {
        var ink = Color.FromArgb(0x2E, 0x29, 0x23);
        float k = size / 16f;
        int stroke = (int)(2 * k + 0.25f), gap = Math.Max(1, (int)(k + 0.5f)), front = Math.Max(3, (int)(3 * k + 0.5f));
        var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.Clear(Color.Transparent);
            using var inkBrush = new SolidBrush(ink);
            using var paper = new SolidBrush(Color.FromArgb(0xFB, 0xF8, 0xF1));
            using (var key = RoundedRect(new RectangleF(0, 0, size, size), 4 * k)) g.FillPath(inkBrush, key);
            var face = new Rectangle(1, 1, size - 2, size - 1 - front);
            using (var top = RoundedRect(face, 3 * k)) g.FillPath(paper, top);

            // 짧은 획(2칸)·긴 획(4칸)·밑줄 커서(가로 2칸)를 가운데에. 커서는 긴 획의 바닥에 맞춘다
            g.SmoothingMode = SmoothingMode.None;
            int width = stroke * 4 + gap * 2, height = stroke * 4;
            int x = face.X + (face.Width - width) / 2, y = face.Y + (face.Height - height + 1) / 2;
            g.FillRectangle(inkBrush, x, y + stroke, stroke, stroke * 2);
            g.FillRectangle(inkBrush, x + stroke + gap, y, stroke, height);
            g.FillRectangle(inkBrush, x + (stroke + gap) * 2, y + height - stroke, stroke * 2, stroke);
        }
        return bmp;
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
        _appIcon.Dispose();
        DestroyIcon(_appIconHandle);
    }
}
