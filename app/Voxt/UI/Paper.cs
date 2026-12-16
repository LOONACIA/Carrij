using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Voxt.UI;

/// <summary>
/// voxt의 "종이와 타자기" 색. 밝은 테마는 아이보리 종이에 잉크, 어두운 테마는 밤에 쓰는 수첩.
/// 빨강은 타자기 리본의 빨간 잉크 (녹음 점·음량 표시·고른 것). 오류는 리본과 섞이지 않게 따로 Danger를 쓴다
/// (밝은 종이에서는 더 짙게, 어두운 종이에서는 더 밝게). 글자 색은 종이 위에서 대비 4.5:1 이상.
/// 자체 키(Paper*, Ink*, Ribbon 등)와 함께 Fluent 테마 키도 덮어써서 ComboBox·Button 같은 기본 컨트롤도 같은 색을 쓴다.
/// </summary>
internal static class Paper
{
    /// <summary>타자기 리본 빨강 (오버레이·트레이 아이콘도 같은 색).</summary>
    public static readonly Color RibbonRed = Color.FromRgb(0xC8, 0x3A, 0x32);


    private sealed record Palette(
        Color Desk, Color Sheet, Color SheetHover, Color SheetPressed, Color Edge, Color Rule, Color Margin,
        Color Ink, Color InkSoft, Color InkFaint, Color Ribbon, Color Danger, Color Green, Color Amber,
        Color KeyFace, Color KeyRing, Color Tick);

    private static readonly Palette Light = new(
        Desk: Rgb(0xF1, 0xEA, 0xDC), Sheet: Rgb(0xFB, 0xF8, 0xF1), SheetHover: Rgb(0xF4, 0xEE, 0xE2),
        SheetPressed: Rgb(0xEC, 0xE4, 0xD4), Edge: Rgb(0xDD, 0xD2, 0xBE), Rule: Rgb(0xEA, 0xE1, 0xD0),
        Margin: Color.FromArgb(0x55, 0xC8, 0x3A, 0x32),
        Ink: Rgb(0x2A, 0x25, 0x1F), InkSoft: Rgb(0x6B, 0x61, 0x53), InkFaint: Rgb(0x7A, 0x6F, 0x5F),
        Ribbon: RibbonRed, Danger: Rgb(0xA8, 0x26, 0x1E), Green: Rgb(0x2E, 0x7A, 0x4C), Amber: Rgb(0x94, 0x60, 0x0F),
        KeyFace: Rgb(0xFD, 0xFB, 0xF6), KeyRing: Rgb(0x2E, 0x29, 0x23), Tick: Rgb(0xDE, 0xD4, 0xC1));

    private static readonly Palette Dark = new(
        Desk: Rgb(0x1C, 0x19, 0x16), Sheet: Rgb(0x26, 0x22, 0x1D), SheetHover: Rgb(0x2E, 0x29, 0x23),
        SheetPressed: Rgb(0x35, 0x2F, 0x28), Edge: Rgb(0x3D, 0x36, 0x2E), Rule: Rgb(0x33, 0x2D, 0x26),
        Margin: Color.FromArgb(0x66, 0xE0, 0x5A, 0x50),
        Ink: Rgb(0xEE, 0xE6, 0xD6), InkSoft: Rgb(0xB0, 0xA4, 0x90), InkFaint: Rgb(0x9A, 0x8F, 0x7E),
        Ribbon: Rgb(0xE0, 0x5A, 0x50), Danger: Rgb(0xF2, 0x86, 0x7D), Green: Rgb(0x6F, 0xB8, 0x86), Amber: Rgb(0xD9, 0xA4, 0x4E),
        KeyFace: Rgb(0x30, 0x2B, 0x25), KeyRing: Rgb(0x8E, 0x84, 0x75), Tick: Rgb(0x3E, 0x37, 0x2F));

    /// <summary>창 리소스에 종이 색을 넣는다. 테마가 바뀌면 다시 부른다.</summary>
    public static void Apply(ResourceDictionary resources, bool dark)
    {
        var p = dark ? Dark : Light;
        var keys = new Dictionary<string, Color>
        {
            // voxt 자체 키
            ["PaperDesk"] = p.Desk, ["PaperSheet"] = p.Sheet, ["PaperSheetHover"] = p.SheetHover,
            ["PaperSheetPressed"] = p.SheetPressed, ["PaperEdge"] = p.Edge, ["PaperRule"] = p.Rule,
            ["PaperMargin"] = p.Margin, ["Ink"] = p.Ink, ["InkSoft"] = p.InkSoft, ["InkFaint"] = p.InkFaint,
            ["Ribbon"] = p.Ribbon, ["Danger"] = p.Danger, ["InkGreen"] = p.Green, ["InkAmber"] = p.Amber,
            ["KeyFace"] = p.KeyFace, ["KeyRing"] = p.KeyRing, ["Tick"] = p.Tick,
            // Fluent 테마 키 (기본 컨트롤이 종이 색을 쓰게)
            ["TextFillColorPrimaryBrush"] = p.Ink,
            ["TextFillColorSecondaryBrush"] = p.InkSoft,
            ["TextFillColorTertiaryBrush"] = p.InkFaint,
            ["TextFillColorDisabledBrush"] = p.InkFaint,
            ["ControlFillColorDefaultBrush"] = p.Sheet,
            ["ControlFillColorSecondaryBrush"] = p.SheetHover,
            ["ControlFillColorTertiaryBrush"] = p.SheetPressed,
            ["ControlFillColorInputActiveBrush"] = p.Sheet,
            ["ControlStrokeColorDefaultBrush"] = p.Edge,
            ["ControlStrokeColorSecondaryBrush"] = p.Edge,
            ["ControlElevationBorderBrush"] = p.Edge,
            ["ControlStrongStrokeColorDefaultBrush"] = p.InkFaint,
            ["CardBackgroundFillColorDefaultBrush"] = p.Sheet,
            ["CardStrokeColorDefaultBrush"] = p.Edge,
            ["DividerStrokeColorDefaultBrush"] = p.Rule,
            ["SubtleFillColorSecondaryBrush"] = p.SheetHover,
            ["SubtleFillColorTertiaryBrush"] = p.SheetPressed,
            ["AccentFillColorDefaultBrush"] = p.Ribbon,
            ["AccentTextFillColorPrimaryBrush"] = p.Ribbon,
            ["SystemFillColorCriticalBrush"] = p.Danger,
            ["SystemFillColorSuccessBrush"] = p.Green,
            ["SystemFillColorCautionBrush"] = p.Amber,
            ["SolidBackgroundFillColorBaseBrush"] = p.Desk,
            ["AcrylicBackgroundFillColorDefaultBrush"] = p.Sheet, // ComboBox 펼친 목록
            ["SubtleFillColorTransparentBrush"] = Colors.Transparent,
        };
        foreach (var (key, color) in keys)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            resources[key] = brush;
        }
    }

    /// <summary>Windows 앱 테마가 어두움인지 (설정 → 개인 설정 → 색 → 앱 모드).</summary>
    public static bool SystemIsDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
    }

    private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);
}
