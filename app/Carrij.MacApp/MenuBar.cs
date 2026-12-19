using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Carrij.Mac;

namespace Carrij.MacApp;

/// <summary>
/// 메뉴 막대 아이콘 (Windows의 트레이 아이콘에 해당). 메뉴는 설정·종료 두 줄, 지금 상태는 아이콘에 마우스를 올렸을 때의 글자.
/// 알림은 macOS 알림 센터로.
/// </summary>
internal sealed class MenuBar : ITrayStatus, IDisposable
{
    private readonly Application _app;
    private readonly TrayIcon _icon;

    public MenuBar(Application app, Action showSettings, Action exit)
    {
        _app = app;
        var settings = new NativeMenuItem(UiText.Current.SettingsMenu);
        settings.Click += (_, _) => showSettings();
        var quit = new NativeMenuItem(UiText.Current.QuitMenu);
        quit.Click += (_, _) => exit();
        _icon = new TrayIcon
        {
            Icon = new WindowIcon(DrawKey()),
            ToolTipText = "Carrij",
            Menu = [settings, new NativeMenuItemSeparator(), quit],
            IsVisible = true,
        };
        // 메뉴 막대의 밝은·어두운 모양에 맞춰 macOS가 색을 칠한다
        MacOSProperties.SetIsTemplateIcon(_icon, true);
        TrayIcon.SetIcons(app, [_icon]);
    }

    public void SetStatus(string status) => Dispatcher.UIThread.Post(() => _icon.ToolTipText = $"Carrij · {status}");

    public void ShowNotice(string title, string text)
    {
        Log.Info($"알림: {title} · {text}");
        MacNotifications.Show(title, text);
    }

    /// <summary>
    /// 18pt 메뉴 막대용 타자기 키 (트레이 아이콘의 작은 크기 원안: 키 테두리, 둥근 끝 말소리 세 획, 밑줄 커서).
    /// 템플릿 이미지라 검정만 쓴다.
    /// </summary>
    private static Bitmap DrawKey()
    {
        var bitmap = new RenderTargetBitmap(new PixelSize(36, 36), new Vector(144, 144));
        using (var g = bitmap.CreateDrawingContext())
        // 36픽셀·144dpi 판은 24단위다: 18단위 그림을 가운데로 (옮기지 않으면 왼쪽 위로 치우친다)
        using (g.PushTransform(Matrix.CreateTranslation(3, 3)))
        {
            var ink = Brushes.Black;
            g.DrawRectangle(null, new Pen(ink, 1.5), new RoundedRect(new Rect(1.25, 1.25, 15.5, 15.5), 4));
            var wave = new Pen(ink, 2, lineCap: PenLineCap.Round);
            g.DrawLine(wave, new Point(5, 7.5), new Point(5, 10));
            g.DrawLine(wave, new Point(8, 5.5), new Point(8, 12));
            g.DrawLine(wave, new Point(11, 8.25), new Point(11, 9.25));
            g.FillRectangle(ink, new Rect(10.5, 11, 3.5, 2));
        }
        return bitmap;
    }

    public void Dispose()
    {
        TrayIcon.SetIcons(_app, []);
        _icon.Dispose();
    }
}
