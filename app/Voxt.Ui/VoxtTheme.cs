using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Voxt.Ui;

/// <summary>
/// voxt 공용 색상·글꼴 팔레트 (Calm Studio / Tactile Slate).
/// 밝은·어두운 테마 모두 WCAG AA 대비를 지키며, macOS와 Windows 어디서나 자연스러운 중립 바탕 위에
/// voxt의 어쿠스틱 코랄(녹음·핵심 강조)을 포인트로 쓴다.
/// </summary>
internal static class VoxtTheme
{
    static VoxtTheme() => Controls.SwitchMotion.Register();

    private sealed record Palette(
        Color CanvasBg, Color SurfaceBg, Color SurfaceSubtle, Color SurfaceHover, Color SurfacePressed,
        Color ControlBg, Color ControlHover, Color ControlPressed,
        Color BorderSubtle, Color BorderDivider, Color BorderControl, Color BorderControlHover,
        Color TextPrimary, Color TextSecondary, Color TextMuted, Color TextOnAccent,
        Color Accent, Color AccentButton, Color AccentButtonHover, Color AccentButtonPressed,
        Color AccentSoft, Color AccentBorder,
        Color FocusRing,
        Color IconBadgeBg, Color IconGlyph,
        Color KeycapBg, Color KeycapBorder, Color KeycapLip,
        Color MeterTrack,
        Color SwitchTrackOff, Color SwitchTrackOffHover, Color SwitchKnob,
        Color SegmentTrack, Color SegmentActiveBg,
        Color CodeBg, Color CodeBorder,
        Color StatusSuccess, Color StatusSuccessBg, Color StatusSuccessBorder,
        Color StatusWarning, Color StatusWarningBg, Color StatusWarningBorder,
        Color StatusDanger, Color StatusDangerBg, Color StatusDangerBorder,
        Color StatusInfo, Color StatusInfoBg, Color StatusInfoBorder);

    private static readonly Palette Light = new(
        CanvasBg: Rgb(0xF4, 0xF4, 0xF6),
        SurfaceBg: Rgb(0xFF, 0xFF, 0xFF),
        SurfaceSubtle: Rgb(0xF7, 0xF7, 0xFA),
        SurfaceHover: Rgb(0xF2, 0xF2, 0xF6),
        SurfacePressed: Rgb(0xE8, 0xE8, 0xEF),
        ControlBg: Rgb(0xFF, 0xFF, 0xFF),
        ControlHover: Rgb(0xF5, 0xF5, 0xF8),
        ControlPressed: Rgb(0xEA, 0xEA, 0xF0),
        BorderSubtle: Rgb(0xE3, 0xE3, 0xE9),
        BorderDivider: Rgb(0xEE, 0xEE, 0xF3),
        BorderControl: Rgb(0xD2, 0xD2, 0xDC),
        BorderControlHover: Rgb(0x9E, 0x9E, 0xAE),
        TextPrimary: Rgb(0x18, 0x18, 0x1B),
        TextSecondary: Rgb(0x52, 0x52, 0x5B),
        TextMuted: Rgb(0x6C, 0x6C, 0x76),
        TextOnAccent: Rgb(0xFF, 0xFF, 0xFF),
        Accent: Rgb(0xCF, 0x32, 0x25),
        AccentButton: Rgb(0xCF, 0x32, 0x25),
        AccentButtonHover: Rgb(0xB8, 0x2A, 0x1E),
        AccentButtonPressed: Rgb(0x9E, 0x22, 0x18),
        AccentSoft: Color.FromArgb(0x16, 0xCF, 0x32, 0x25),
        AccentBorder: Color.FromArgb(0x52, 0xCF, 0x32, 0x25),
        FocusRing: Rgb(0x25, 0x63, 0xEB),
        IconBadgeBg: Rgb(0xF2, 0xF2, 0xF7),
        IconGlyph: Rgb(0x4A, 0x4A, 0x55),
        KeycapBg: Rgb(0xFF, 0xFF, 0xFF),
        KeycapBorder: Rgb(0xD0, 0xD0, 0xDA),
        KeycapLip: Rgb(0xBC, 0xBC, 0xC9),
        MeterTrack: Rgb(0xE2, 0xE2, 0xEA),
        SwitchTrackOff: Rgb(0xCE, 0xCE, 0xD9),
        SwitchTrackOffHover: Rgb(0xB8, 0xB8, 0xC6),
        SwitchKnob: Rgb(0xFF, 0xFF, 0xFF),
        SegmentTrack: Rgb(0xEC, 0xEC, 0xF1),
        SegmentActiveBg: Rgb(0xFF, 0xFF, 0xFF),
        CodeBg: Rgb(0xF3, 0xF3, 0xF7),
        CodeBorder: Rgb(0xE0, 0xE0, 0xE8),
        StatusSuccess: Rgb(0x15, 0x80, 0x3D),
        StatusSuccessBg: Rgb(0xEC, 0xF9, 0xF0),
        StatusSuccessBorder: Rgb(0xBB, 0xE6, 0xC7),
        StatusWarning: Rgb(0xA1, 0x5C, 0x07),
        StatusWarningBg: Rgb(0xFE, 0xF7, 0xE6),
        StatusWarningBorder: Rgb(0xF3, 0xD8, 0x97),
        StatusDanger: Rgb(0xB9, 0x1C, 0x1C),
        StatusDangerBg: Rgb(0xFE, 0xF2, 0xF2),
        StatusDangerBorder: Rgb(0xF7, 0xC4, 0xC4),
        StatusInfo: Rgb(0x1D, 0x4E, 0xD8),
        StatusInfoBg: Rgb(0xEF, 0xF6, 0xFF),
        StatusInfoBorder: Rgb(0xBF, 0xDB, 0xFE));

    private static readonly Palette Dark = new(
        CanvasBg: Rgb(0x14, 0x14, 0x17),
        SurfaceBg: Rgb(0x1E, 0x1E, 0x24),
        SurfaceSubtle: Rgb(0x18, 0x18, 0x1D),
        SurfaceHover: Rgb(0x27, 0x27, 0x2F),
        SurfacePressed: Rgb(0x30, 0x30, 0x3A),
        ControlBg: Rgb(0x26, 0x26, 0x2E),
        ControlHover: Rgb(0x30, 0x30, 0x3A),
        ControlPressed: Rgb(0x3A, 0x3A, 0x46),
        BorderSubtle: Rgb(0x2C, 0x2C, 0x36),
        BorderDivider: Rgb(0x27, 0x27, 0x30),
        BorderControl: Rgb(0x3C, 0x3C, 0x49),
        BorderControlHover: Rgb(0x57, 0x57, 0x68),
        TextPrimary: Rgb(0xF4, 0xF4, 0xF6),
        TextSecondary: Rgb(0xA8, 0xA8, 0xB4),
        TextMuted: Rgb(0x8C, 0x8C, 0x99),
        TextOnAccent: Rgb(0xFF, 0xFF, 0xFF),
        Accent: Rgb(0xEE, 0x57, 0x4A),
        AccentButton: Rgb(0xCF, 0x34, 0x28),
        AccentButtonHover: Rgb(0xDF, 0x42, 0x35),
        AccentButtonPressed: Rgb(0xB8, 0x2B, 0x20),
        AccentSoft: Color.FromArgb(0x24, 0xEE, 0x57, 0x4A),
        AccentBorder: Color.FromArgb(0x6E, 0xEE, 0x57, 0x4A),
        FocusRing: Rgb(0x60, 0xA5, 0xFA),
        IconBadgeBg: Rgb(0x28, 0x28, 0x31),
        IconGlyph: Rgb(0xB6, 0xB6, 0xC4),
        KeycapBg: Rgb(0x29, 0x29, 0x33),
        KeycapBorder: Rgb(0x45, 0x45, 0x54),
        KeycapLip: Rgb(0x12, 0x12, 0x17),
        MeterTrack: Rgb(0x30, 0x30, 0x3B),
        SwitchTrackOff: Rgb(0x3D, 0x3D, 0x4B),
        SwitchTrackOffHover: Rgb(0x4E, 0x4E, 0x5F),
        SwitchKnob: Rgb(0xFF, 0xFF, 0xFF),
        SegmentTrack: Rgb(0x14, 0x14, 0x18),
        SegmentActiveBg: Rgb(0x2C, 0x2C, 0x36),
        CodeBg: Rgb(0x13, 0x13, 0x17),
        CodeBorder: Rgb(0x2D, 0x2D, 0x38),
        StatusSuccess: Rgb(0x4A, 0xDE, 0x80),
        StatusSuccessBg: Rgb(0x14, 0x2A, 0x1D),
        StatusSuccessBorder: Rgb(0x1F, 0x4A, 0x31),
        StatusWarning: Rgb(0xFB, 0xBF, 0x24),
        StatusWarningBg: Rgb(0x2A, 0x21, 0x12),
        StatusWarningBorder: Rgb(0x4D, 0x3A, 0x17),
        StatusDanger: Rgb(0xF8, 0x71, 0x71),
        StatusDangerBg: Rgb(0x2C, 0x16, 0x18),
        StatusDangerBorder: Rgb(0x52, 0x23, 0x27),
        StatusInfo: Rgb(0x60, 0xA5, 0xFA),
        StatusInfoBg: Rgb(0x15, 0x20, 0x36),
        StatusInfoBorder: Rgb(0x22, 0x3B, 0x64));

    public static void Apply(IResourceDictionary resources)
    {
        resources.ThemeDictionaries[ThemeVariant.Light] = BrushesFor(Light);
        resources.ThemeDictionaries[ThemeVariant.Dark] = BrushesFor(Dark);

        var korean = OperatingSystem.IsMacOS() ? "Apple SD Gothic Neo" : "Malgun Gothic";
        resources["BodyFont"] = new FontFamily(OperatingSystem.IsWindows()
            ? "Segoe UI Variable, Segoe UI, Malgun Gothic"
            : korean);
        resources["MonoFont"] = new FontFamily(OperatingSystem.IsMacOS()
            ? $"Menlo, avares://Voxt.Ui/Fonts#Courier Prime, {korean}"
            : $"Cascadia Mono, Consolas, avares://Voxt.Ui/Fonts#Courier Prime, {korean}");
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
            ["SwitchTrackOff"] = p.SwitchTrackOff,
            ["SwitchTrackOffHover"] = p.SwitchTrackOffHover,
            ["SwitchKnob"] = p.SwitchKnob,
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

            // Fluent 기본 리소스 덮어쓰기 (TextBox·ScrollViewer 등 기본 컨트롤이 자연스럽게 녹아들도록)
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
