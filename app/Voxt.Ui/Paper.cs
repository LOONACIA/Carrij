using Avalonia.Controls;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace Voxt.Ui;

public static class Paper
{
    /// <summary>타자기 리본 빨강 (오버레이·트레이 아이콘도 같은 색).</summary>
    public static readonly Color RibbonRed = Color.FromRgb(0xC8, 0x3A, 0x32);

    static Paper() => Controls.SwitchMotion.Register();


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

    public static void Apply(IResourceDictionary resources)
    {
        resources.ThemeDictionaries[ThemeVariant.Light] = BrushesFor(Light);
        resources.ThemeDictionaries[ThemeVariant.Dark] = BrushesFor(Dark);
        var korean = OperatingSystem.IsMacOS() ? "Apple SD Gothic Neo" : "Malgun Gothic";
        resources["Body"] = new FontFamily(OperatingSystem.IsWindows() ? "Segoe UI, Malgun Gothic" : korean);
        resources["Serif"] = new FontFamily("avares://Voxt.Ui/Fonts#MaruBuri, Batang");
        resources["Typewriter"] = new FontFamily($"avares://Voxt.Ui/Fonts#Courier Prime, {korean}");
    }

    private static ResourceDictionary BrushesFor(Palette p)
    {
        var keys = new Dictionary<string, Color>
        {
            // voxt 자체 키
            ["PaperDesk"] = p.Desk, ["PaperSheet"] = p.Sheet, ["PaperSheetHover"] = p.SheetHover,
            ["PaperSheetPressed"] = p.SheetPressed, ["PaperEdge"] = p.Edge, ["PaperRule"] = p.Rule,
            ["PaperMargin"] = p.Margin, ["Ink"] = p.Ink, ["InkSoft"] = p.InkSoft, ["InkFaint"] = p.InkFaint,
            ["Ribbon"] = p.Ribbon, ["Danger"] = p.Danger, ["InkGreen"] = p.Green, ["InkAmber"] = p.Amber,
            ["KeyFace"] = p.KeyFace, ["KeyRing"] = p.KeyRing, ["Tick"] = p.Tick,
            ["SystemControlPageBackgroundChromeLowBrush"] = p.Desk,
            ["SystemControlPageTextBaseHighBrush"] = p.Ink,
            ["SystemControlDescriptionTextForegroundBrush"] = p.InkSoft,
            ["SystemControlErrorTextForegroundBrush"] = p.Danger,
            ["SystemControlHighlightAccentBrush"] = p.Ribbon,
            ["ComboBoxDropDownBackground"] = p.Sheet,
            ["ComboBoxDropDownBorderBrush"] = p.Edge,
            ["ComboBoxDropDownGlyphForeground"] = p.InkSoft,
            ["ComboBoxPlaceHolderForeground"] = p.InkFaint,
            ["TextControlBackgroundFocused"] = p.Sheet,
            ["TextControlBorderBrushFocused"] = p.Ink,
            ["TextControlForegroundFocused"] = p.Ink,
            ["TextControlPlaceholderForeground"] = p.InkFaint,
        };
        foreach (var prefix in new[] { "Button", "ComboBox", "TextControl" })
        {
            keys[prefix + "Background"] = p.Sheet;
            keys[prefix + "BackgroundPointerOver"] = p.SheetHover;
            keys[prefix + "BackgroundDisabled"] = p.Sheet;
            keys[prefix + "Foreground"] = p.Ink;
            keys[prefix + "ForegroundDisabled"] = p.InkFaint;
            keys[prefix + "BorderBrush"] = p.Edge;
            keys[prefix + "BorderBrushPointerOver"] = p.InkSoft;
            keys[prefix + "BorderBrushDisabled"] = p.Edge;
            if (prefix != "ComboBox") keys[prefix + "ForegroundPointerOver"] = p.Ink;
            if (prefix == "TextControl") continue;
            keys[prefix + "BackgroundPressed"] = p.SheetPressed;
            keys[prefix + "BorderBrushPressed"] = p.Ink;
        }
        keys["ButtonForegroundPressed"] = p.Ink;
        var result = new ResourceDictionary();
        foreach (var (key, color) in keys) result[key] = new SolidColorBrush(color);
        return result;
    }

    private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);
}
