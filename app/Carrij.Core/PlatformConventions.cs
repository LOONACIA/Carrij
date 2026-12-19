namespace Carrij;

/// <summary>설정의 표준 키 이름과 별개로, 운영체제마다 다른 표시와 단축키 제한.</summary>
public sealed class PlatformConventions
{
    public static PlatformConventions Windows { get; } = new(
        "Windows", "Ctrl", "Win", "Alt",
        ["Alt+Tab", "Alt+F4", "Win+L", "Ctrl+Alt+Delete", "Win+Space"],
        ["Alt+Shift"]);

    public static PlatformConventions MacOS { get; } = new(
        "macOS", "Control", "Command", "Option",
        ["Win+Tab", "Win+Space", "Ctrl+Space", "Ctrl+Win+Q", "Win+Shift+3", "Win+Shift+4", "Win+Shift+5"],
        []);

    public string OsName { get; }
    public string Ctrl { get; }
    public string Win { get; }
    public string Alt { get; }
    public string Shift => "Shift";
    private readonly HashSet<string> _reserved;
    private readonly HashSet<string> _modifierConflicts;

    private PlatformConventions(string osName, string ctrl, string win, string alt,
        string[] reserved, string[] modifierConflicts)
    {
        OsName = osName;
        Ctrl = ctrl;
        Win = win;
        Alt = alt;
        _reserved = new(reserved, StringComparer.OrdinalIgnoreCase);
        _modifierConflicts = new(modifierConflicts, StringComparer.OrdinalIgnoreCase);
    }

    internal bool IsReserved(string combo) => _reserved.Contains(combo);
    internal bool HasModifierConflict(string combo) => _modifierConflicts.Contains(combo);

    internal string ModifierName(string name) => name switch
    {
        "Ctrl" => Ctrl,
        "Win" => Win,
        "Alt" => Alt,
        "Shift" => Shift,
        _ => name,
    };
}
