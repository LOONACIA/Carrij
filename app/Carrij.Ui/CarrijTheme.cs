using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Carrij.Ui;

/// <summary>
/// Carrij 공용 색상·글꼴 팔레트 ("종이와 타자기").
/// 밝은 테마는 아이보리 종이와 잉크, 어두운 테마는 밤의 수첩. 타자기 리본 빨강은 녹음·켜짐·주요 단추에만,
/// 키보드 포커스 테두리는 만년필 파랑으로 또렷하게 보인다. 흐린 글자까지 WCAG AA 대비를 지킨다.
/// </summary>
internal static class CarrijTheme
{
    static CarrijTheme() => Controls.SwitchMotion.Register();

    private sealed record Palette(
        Color CanvasBg, Color SurfaceBg, Color SurfaceSubtle, Color SurfaceHover, Color SurfacePressed,
        Color ControlBg, Color ControlHover, Color ControlPressed,
        Color BorderSubtle, Color BorderDivider, Color BorderControl, Color BorderControlHover,
        Color PaperMargin,
        Color TextPrimary, Color TextSecondary, Color TextMuted, Color TextOnAccent,
        Color Accent, Color AccentButton, Color AccentButtonHover, Color AccentButtonPressed,
        Color AccentSoft, Color AccentBorder,
        Color FocusRing,
        Color IconBadgeBg, Color IconGlyph,
        Color KeycapBg, Color KeycapBorder, Color KeycapLip,
        Color MeterTrack,
        Color CheckBoxBorder,
        Color SegmentTrack, Color SegmentActiveBg,
        Color CodeBg, Color CodeBorder,
        Color StatusSuccess, Color StatusSuccessBg, Color StatusSuccessBorder,
        Color StatusWarning, Color StatusWarningBg, Color StatusWarningBorder,
        Color StatusDanger, Color StatusDangerBg, Color StatusDangerBorder,
        Color StatusInfo, Color StatusInfoBg, Color StatusInfoBorder);

    private static readonly Palette Light = new(
        CanvasBg: Rgb(0xF1, 0xEA, 0xDC),
        SurfaceBg: Rgb(0xFB, 0xF8, 0xF1),
        SurfaceSubtle: Rgb(0xF4, 0xEE, 0xE2),
        SurfaceHover: Rgb(0xF2, 0xEB, 0xDF),
        SurfacePressed: Rgb(0xEA, 0xE0, 0xCE),
        ControlBg: Rgb(0xFD, 0xFB, 0xF6),
        ControlHover: Rgb(0xF4, 0xEE, 0xE2),
        ControlPressed: Rgb(0xEB, 0xE2, 0xD1),
        BorderSubtle: Rgb(0xDB, 0xD0, 0xBC),
        BorderDivider: Rgb(0xE9, 0xE0, 0xCE),
        BorderControl: Rgb(0xB3, 0xA7, 0x93),
        BorderControlHover: Rgb(0x5E, 0x54, 0x47),
        PaperMargin: Color.FromArgb(0x52, 0xC8, 0x3A, 0x32),
        TextPrimary: Rgb(0x2A, 0x25, 0x1F),
        TextSecondary: Rgb(0x5E, 0x54, 0x47),
        TextMuted: Rgb(0x6E, 0x63, 0x54),
        TextOnAccent: Rgb(0xFB, 0xF8, 0xF1),
        Accent: Rgb(0xC8, 0x3A, 0x32),
        AccentButton: Rgb(0xC2, 0x35, 0x2D),
        AccentButtonHover: Rgb(0xAD, 0x2C, 0x25),
        AccentButtonPressed: Rgb(0x94, 0x23, 0x1D),
        AccentSoft: Color.FromArgb(0x18, 0xC8, 0x3A, 0x32),
        AccentBorder: Color.FromArgb(0x66, 0xC8, 0x3A, 0x32),
        FocusRing: Rgb(0x24, 0x57, 0xA6),
        IconBadgeBg: Rgb(0xF2, 0xEB, 0xDD),
        IconGlyph: Rgb(0x5E, 0x54, 0x47),
        KeycapBg: Rgb(0xFD, 0xFB, 0xF6),
        KeycapBorder: Rgb(0x33, 0x2D, 0x26),
        KeycapLip: Rgb(0x5A, 0x50, 0x44),
        MeterTrack: Rgb(0xD8, 0xCE, 0xBC),
        CheckBoxBorder: Rgb(0x6B, 0x61, 0x53),
        SegmentTrack: Rgb(0xED, 0xE5, 0xD5),
        SegmentActiveBg: Rgb(0xFB, 0xF8, 0xF1),
        CodeBg: Rgb(0xF4, 0xEE, 0xE2),
        CodeBorder: Rgb(0xDD, 0xD2, 0xBE),
        StatusSuccess: Rgb(0x24, 0x6A, 0x40),
        StatusSuccessBg: Rgb(0xED, 0xF6, 0xEE),
        StatusSuccessBorder: Rgb(0xBB, 0xD7, 0xC2),
        StatusWarning: Rgb(0x8C, 0x56, 0x0B),
        StatusWarningBg: Rgb(0xFA, 0xF2, 0xDF),
        StatusWarningBorder: Rgb(0xE4, 0xCD, 0x9C),
        StatusDanger: Rgb(0xA8, 0x26, 0x1E),
        StatusDangerBg: Rgb(0xFB, 0xF0, 0xEE),
        StatusDangerBorder: Rgb(0xE7, 0xB9, 0xB5),
        StatusInfo: Rgb(0x24, 0x57, 0xA6),
        StatusInfoBg: Rgb(0xEE, 0xF3, 0xFA),
        StatusInfoBorder: Rgb(0xBC, 0xCE, 0xE8));

    private static readonly Palette Dark = new(
        CanvasBg: Rgb(0x1C, 0x19, 0x16),
        SurfaceBg: Rgb(0x26, 0x22, 0x1D),
        SurfaceSubtle: Rgb(0x20, 0x1C, 0x18),
        SurfaceHover: Rgb(0x2F, 0x2A, 0x24),
        SurfacePressed: Rgb(0x37, 0x31, 0x2A),
        ControlBg: Rgb(0x2E, 0x29, 0x23),
        ControlHover: Rgb(0x38, 0x32, 0x2B),
        ControlPressed: Rgb(0x41, 0x3A, 0x32),
        BorderSubtle: Rgb(0x3F, 0x38, 0x30),
        BorderDivider: Rgb(0x34, 0x2E, 0x27),
        BorderControl: Rgb(0x5C, 0x52, 0x46),
        BorderControlHover: Rgb(0x9A, 0x8E, 0x7D),
        PaperMargin: Color.FromArgb(0x66, 0xE4, 0x5D, 0x53),
        TextPrimary: Rgb(0xEE, 0xE6, 0xD6),
        TextSecondary: Rgb(0xBE, 0xB2, 0x9E),
        TextMuted: Rgb(0xA3, 0x97, 0x85),
        TextOnAccent: Rgb(0xFD, 0xFB, 0xF6),
        Accent: Rgb(0xE4, 0x5D, 0x53),
        AccentButton: Rgb(0xC8, 0x3B, 0x33),
        AccentButtonHover: Rgb(0xDA, 0x48, 0x3F),
        AccentButtonPressed: Rgb(0xB2, 0x31, 0x2A),
        AccentSoft: Color.FromArgb(0x26, 0xE4, 0x5D, 0x53),
        AccentBorder: Color.FromArgb(0x78, 0xE4, 0x5D, 0x53),
        FocusRing: Rgb(0x6A, 0xA8, 0xF8),
        IconBadgeBg: Rgb(0x2F, 0x2A, 0x24),
        IconGlyph: Rgb(0xBE, 0xB2, 0x9E),
        KeycapBg: Rgb(0x30, 0x2B, 0x25),
        KeycapBorder: Rgb(0x9A, 0x8E, 0x7D),
        KeycapLip: Rgb(0x18, 0x15, 0x12),
        MeterTrack: Rgb(0x44, 0x3D, 0x35),
        CheckBoxBorder: Rgb(0x9A, 0x8E, 0x7D),
        SegmentTrack: Rgb(0x1D, 0x19, 0x16),
        SegmentActiveBg: Rgb(0x30, 0x2B, 0x25),
        CodeBg: Rgb(0x1E, 0x1A, 0x16),
        CodeBorder: Rgb(0x3E, 0x37, 0x2F),
        StatusSuccess: Rgb(0x70, 0xC2, 0x8C),
        StatusSuccessBg: Rgb(0x1C, 0x2A, 0x21),
        StatusSuccessBorder: Rgb(0x2D, 0x4A, 0x37),
        StatusWarning: Rgb(0xE3, 0xAD, 0x54),
        StatusWarningBg: Rgb(0x2C, 0x23, 0x16),
        StatusWarningBorder: Rgb(0x51, 0x3F, 0x21),
        StatusDanger: Rgb(0xF2, 0x84, 0x7A),
        StatusDangerBg: Rgb(0x2E, 0x1B, 0x1A),
        StatusDangerBorder: Rgb(0x58, 0x2D, 0x2A),
        StatusInfo: Rgb(0x7A, 0xB4, 0xFA),
        StatusInfoBg: Rgb(0x1A, 0x23, 0x31),
        StatusInfoBorder: Rgb(0x2D, 0x42, 0x60));

    public static void Apply(IResourceDictionary resources)
    {
        resources.ThemeDictionaries[ThemeVariant.Light] = BrushesFor(Light);
        resources.ThemeDictionaries[ThemeVariant.Dark] = BrushesFor(Dark);

        var korean = OperatingSystem.IsMacOS() ? "Apple SD Gothic Neo" : "Malgun Gothic";
        resources["BodyFont"] = new FontFamily(OperatingSystem.IsWindows()
            ? "Segoe UI Variable, Segoe UI, Malgun Gothic"
            : korean);
        resources["SerifFont"] = new FontFamily("avares://Carrij.Ui/Fonts#MaruBuri, Batang, AppleMyungjo");
        resources["MonoFont"] = new FontFamily($"avares://Carrij.Ui/Fonts#Courier Prime, {korean}");
    }

    private static ResourceDictionary BrushesFor(Palette p)
    {
        var keys = new Dictionary<string, Color>
        {
            ["CanvasBg"] = p.CanvasBg,
            ["SurfaceBg"] = p.SurfaceBg,
            ["SurfaceSubtle"] = p.SurfaceSubtle,
            ["SurfaceHover"] = p.SurfaceHover,
            ["SurfacePressed"] = p.SurfacePressed,
            ["ControlBg"] = p.ControlBg,
            ["ControlHover"] = p.ControlHover,
            ["ControlPressed"] = p.ControlPressed,
            ["BorderSubtle"] = p.BorderSubtle,
            ["BorderDivider"] = p.BorderDivider,
            ["BorderControl"] = p.BorderControl,
            ["BorderControlHover"] = p.BorderControlHover,
            ["PaperMargin"] = p.PaperMargin,
            ["TextPrimary"] = p.TextPrimary,
            ["TextSecondary"] = p.TextSecondary,
            ["TextMuted"] = p.TextMuted,
            ["TextOnAccent"] = p.TextOnAccent,
            ["Accent"] = p.Accent,
            ["AccentButton"] = p.AccentButton,
            ["AccentButtonHover"] = p.AccentButtonHover,
            ["AccentButtonPressed"] = p.AccentButtonPressed,
            ["AccentSoft"] = p.AccentSoft,
            ["AccentBorder"] = p.AccentBorder,
            ["FocusRing"] = p.FocusRing,
            ["IconBadgeBg"] = p.IconBadgeBg,
            ["IconGlyph"] = p.IconGlyph,
            ["KeycapBg"] = p.KeycapBg,
            ["KeycapBorder"] = p.KeycapBorder,
            ["KeycapLip"] = p.KeycapLip,
            ["MeterTrack"] = p.MeterTrack,
            ["CheckBoxBorder"] = p.CheckBoxBorder,
            ["SegmentTrack"] = p.SegmentTrack,
            ["SegmentActiveBg"] = p.SegmentActiveBg,
            ["CodeBg"] = p.CodeBg,
            ["CodeBorder"] = p.CodeBorder,
            ["StatusSuccess"] = p.StatusSuccess,
            ["StatusSuccessBg"] = p.StatusSuccessBg,
            ["StatusSuccessBorder"] = p.StatusSuccessBorder,
            ["StatusWarning"] = p.StatusWarning,
            ["StatusWarningBg"] = p.StatusWarningBg,
            ["StatusWarningBorder"] = p.StatusWarningBorder,
            ["StatusDanger"] = p.StatusDanger,
            ["StatusDangerBg"] = p.StatusDangerBg,
            ["StatusDangerBorder"] = p.StatusDangerBorder,
            ["StatusInfo"] = p.StatusInfo,
            ["StatusInfoBg"] = p.StatusInfoBg,
            ["StatusInfoBorder"] = p.StatusInfoBorder,

            // Fluent 기본 리소스 덮어쓰기 (TextBox·ScrollViewer 등 기본 컨트롤이 종이 위에 자연스럽게 녹아들도록)
            ["SystemControlPageBackgroundChromeLowBrush"] = p.CanvasBg,
            ["SystemControlPageTextBaseHighBrush"] = p.TextPrimary,
            ["SystemControlDescriptionTextForegroundBrush"] = p.TextSecondary,
            ["SystemControlErrorTextForegroundBrush"] = p.StatusDanger,
            ["SystemControlHighlightAccentBrush"] = p.Accent,
            ["ComboBoxDropDownBackground"] = p.SurfaceBg,
            ["ComboBoxDropDownBorderBrush"] = p.BorderSubtle,
            ["ComboBoxDropDownGlyphForeground"] = p.TextSecondary,
            ["ComboBoxPlaceHolderForeground"] = p.TextMuted,
            ["TextControlBackgroundFocused"] = p.ControlBg,
            ["TextControlBorderBrushFocused"] = p.FocusRing,
            ["TextControlForegroundFocused"] = p.TextPrimary,
            ["TextControlPlaceholderForeground"] = p.TextMuted,
            ["TextControlSelectionHighlightColor"] = p.AccentSoft,
        };

        foreach (var prefix in new[] { "Button", "ComboBox", "TextControl" })
        {
            keys[prefix + "Background"] = p.ControlBg;
            keys[prefix + "BackgroundPointerOver"] = p.ControlHover;
            keys[prefix + "BackgroundDisabled"] = p.SurfaceSubtle;
            keys[prefix + "Foreground"] = p.TextPrimary;
            keys[prefix + "ForegroundDisabled"] = p.TextMuted;
            keys[prefix + "BorderBrush"] = p.BorderControl;
            keys[prefix + "BorderBrushPointerOver"] = p.BorderControlHover;
            keys[prefix + "BorderBrushDisabled"] = p.BorderSubtle;
            if (prefix != "ComboBox") keys[prefix + "ForegroundPointerOver"] = p.TextPrimary;
            if (prefix == "TextControl") continue;
            keys[prefix + "BackgroundPressed"] = p.ControlPressed;
            keys[prefix + "BorderBrushPressed"] = p.BorderControlHover;
        }
        keys["ButtonForegroundPressed"] = p.TextPrimary;

        var result = new ResourceDictionary();
        foreach (var (key, color) in keys) result[key] = new SolidColorBrush(color);
        return result;
    }

    private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);
}
