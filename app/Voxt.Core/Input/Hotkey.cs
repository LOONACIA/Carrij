using System.Globalization;

namespace Voxt.Input;

/// <summary>
/// 단축키 조합. 각 그룹에서 키가 하나 이상 눌리면 조합이 성립한다.
/// 예: ["Ctrl", "Win"] → {LCtrl, RCtrl} + {LWin, RWin}, ["Alt", "CapsLock"] → {LAlt, RAlt} + {CapsLock}
/// 보조키가 아닌 키(트리거 키)가 있으면 그 키를 마지막에 눌러야 하고, 그 키는 앱에 전달하지 않는다.
/// </summary>
public sealed class Hotkey
{
    private const int VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3;
    private const int VK_LMENU = 0xA4, VK_RMENU = 0xA5, VK_LWIN = 0x5B, VK_RWIN = 0x5C;

    private static readonly Dictionary<string, int[]> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Ctrl"] = [VK_LCONTROL, VK_RCONTROL],
        ["Control"] = [VK_LCONTROL, VK_RCONTROL],
        ["LCtrl"] = [VK_LCONTROL],
        ["RCtrl"] = [VK_RCONTROL],
        ["Win"] = [VK_LWIN, VK_RWIN],
        ["LWin"] = [VK_LWIN],
        ["RWin"] = [VK_RWIN],
        ["Alt"] = [VK_LMENU, VK_RMENU],
        ["LAlt"] = [VK_LMENU],
        ["RAlt"] = [VK_RMENU],
        ["Shift"] = [VK_LSHIFT, VK_RSHIFT],
        ["LShift"] = [VK_LSHIFT],
        ["RShift"] = [VK_RSHIFT],
    };

    /// <summary>보조키가 아닌 일반 키의 이름 (가상 키 코드 → 이름). 이름은 대소문자를 구분하지 않고 해석한다.</summary>
    private static readonly Dictionary<int, string> KeyNames = BuildKeyNames();

    private static readonly Dictionary<string, int> KeyCodes =
        KeyNames.ToDictionary(kv => kv.Value, kv => kv.Key, StringComparer.OrdinalIgnoreCase);

    /// <summary>화면에 보여 줄 때 띄어 쓰는 이름.</summary>
    private static readonly Dictionary<string, string> Pretty = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CapsLock"] = "Caps Lock", ["ScrollLock"] = "Scroll Lock", ["NumLock"] = "Num Lock",
        ["PageUp"] = "Page Up", ["PageDown"] = "Page Down", ["PrintScreen"] = "Print Screen",
    };

    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Cmd"] = "Win", ["Command"] = "Win",
        ["LCmd"] = "LWin", ["RCmd"] = "RWin", ["LCommand"] = "LWin", ["RCommand"] = "RWin",
        ["Option"] = "Alt", ["Opt"] = "Alt", ["LOption"] = "LAlt", ["ROption"] = "RAlt",
    };

    internal static string StandardName(string name) => Aliases.GetValueOrDefault(name.Trim(), name);

    private static Dictionary<int, string> BuildKeyNames()
    {
        var names = new Dictionary<int, string>
        {
            [0x08] = "Backspace", [0x09] = "Tab", [0x0D] = "Enter", [0x13] = "Pause", [0x14] = "CapsLock",
            [0x1B] = "Esc", [0x20] = "Space", [0x21] = "PageUp", [0x22] = "PageDown", [0x23] = "End", [0x24] = "Home",
            [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down", [0x2C] = "PrintScreen",
            [0x2D] = "Insert", [0x2E] = "Delete", [0x5D] = "Menu", [0x6A] = "NumMultiply", [0x6B] = "NumPlus",
            [0x6D] = "NumMinus", [0x6E] = "NumDecimal", [0x6F] = "NumDivide", [0x90] = "NumLock", [0x91] = "ScrollLock",
            [0xBA] = "Semicolon", [0xBB] = "Equals", [0xBC] = "Comma", [0xBD] = "Minus", [0xBE] = "Period",
            [0xBF] = "Slash", [0xC0] = "Backtick", [0xDB] = "LBracket", [0xDC] = "Backslash", [0xDD] = "RBracket",
            [0xDE] = "Quote",
        };
        for (int i = 0; i < 26; i++) names[0x41 + i] = ((char)('A' + i)).ToString();
        for (int i = 0; i < 10; i++)
        {
            names[0x30 + i] = i.ToString(CultureInfo.InvariantCulture);
            names[0x60 + i] = $"Num{i}";
        }
        for (int i = 0; i < 24; i++) names[0x70 + i] = $"F{i + 1}";
        return names;
    }

    public int[][] Groups { get; }

    /// <summary>화면 표시용 (예: "Alt+Caps Lock"). 키 사이는 '+'.</summary>
    public string Display { get; }

    /// <summary>보조키가 아닌 키. 있으면 조합의 마지막에 눌러야 하고, 그 키 이벤트는 가로챈다.</summary>
    public IReadOnlySet<int> TriggerKeys { get; }

    /// <summary>Win이나 Alt를 단독으로 뗐을 때 시작 메뉴·메뉴 막대가 열리는 것을 막아야 하는지.</summary>
    public bool NeedsMenuMask { get; }

    private Hotkey(int[][] groups, string display)
    {
        Groups = groups;
        Display = display;
        NeedsMenuMask = groups.Any(g => g.Any(k => k is VK_LWIN or VK_RWIN or VK_LMENU or VK_RMENU));
        TriggerKeys = groups.SelectMany(g => g).Where(k => !IsModifier(k)).ToHashSet();
    }

    public static Hotkey Default => Parse(["Ctrl", "Win"]);

    /// <summary>
    /// 키 이름: Ctrl, Win, Alt, Shift(좌우 구분은 L/R 접두사), F1~F24, A~Z, 0~9, CapsLock·Space·Tab 등(<see cref="KeyNames"/>),
    /// 또는 0x로 시작하는 가상 키 코드.
    /// </summary>
    public static Hotkey Parse(IReadOnlyList<string> keys, PlatformConventions? conventions = null)
    {
        if (keys.Count == 0) throw new FormatException("단축키가 비어 있습니다.");
        var groups = new List<int[]>();
        foreach (var raw in keys)
        {
            var name = StandardName(raw.Trim());
            if (Names.TryGetValue(name, out var vks))
                groups.Add(vks);
            else if (KeyCodes.TryGetValue(name, out int code))
                groups.Add([code]);
            else if (name.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                     && int.TryParse(name[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int vk) && vk is > 0 and < 0xFF)
                groups.Add([vk]);
            else
                throw new FormatException($"알 수 없는 키 이름: {raw}");
        }
        return new Hotkey([.. groups], string.Join("+", keys.Select(k => DisplayName(k.Trim(), conventions))));
    }

    /// <summary>설정 창에서 입력한 가상 키들을 키 이름으로 바꾼다. 좌우 보조키는 구분하지 않는다 (예: 오른쪽 Ctrl → Ctrl).</summary>
    public static List<string> NamesFor(IEnumerable<int> vks)
    {
        var names = new List<string>();
        void Add(string name)
        {
            if (!names.Contains(name)) names.Add(name);
        }
        var keys = vks.ToList();
        // 보조키는 늘 같은 순서로
        if (keys.Any(k => k is VK_LCONTROL or VK_RCONTROL or 0x11)) Add("Ctrl");
        if (keys.Any(k => k is VK_LWIN or VK_RWIN)) Add("Win");
        if (keys.Any(k => k is VK_LMENU or VK_RMENU or 0x12)) Add("Alt");
        if (keys.Any(k => k is VK_LSHIFT or VK_RSHIFT or 0x10)) Add("Shift");
        foreach (var vk in keys.Where(k => !IsModifier(k)))
            Add(KeyNames.TryGetValue(vk, out var name) ? name : $"0x{vk:X2}");
        return names;
    }

    /// <summary>키 이름을 화면 표시용으로 (CapsLock → Caps Lock, 0x14 → Caps Lock).</summary>
    public static string DisplayName(string name, PlatformConventions? conventions = null)
    {
        name = StandardName(name);
        // Windows에서는 기존 설정에 적힌 보조키의 철자와 대소문자를 보존한다.
        if (conventions is not null && conventions != PlatformConventions.Windows && Names.TryGetValue(name, out var group))
        {
            var side = group.Length == 1 ? name[..1].ToUpperInvariant() : "";
            return side + conventions.ModifierName(NamesFor(group)[0]);
        }
        if (name.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(name[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int vk)
            && KeyNames.TryGetValue(vk, out var known))
            name = known;
        else if (KeyCodes.TryGetValue(name, out int code))
            name = KeyNames[code]; // 대소문자를 표준 이름으로
        return Pretty.TryGetValue(name, out var pretty) ? pretty : name;
    }

    /// <summary>
    /// 설정 창에서 쓸 수 있는 조합인지.
    /// 보조키 두 개 이상, 보조키와 일반 키 하나, 또는 F13~F24 단독을 허용한다.
    /// </summary>
    /// <returns>쓸 수 없으면 그 이유, 쓸 수 있으면 null.</returns>
    public static string? ValidateForSettings(IReadOnlyList<string> names, PlatformConventions? conventions = null)
    {
        var c = conventions ?? PlatformConventions.Windows;
        // Windows의 기존 입력은 대소문자·좌우 구분까지 종전과 같은 규칙으로 검사한다.
        if (c != PlatformConventions.Windows || names.Any(n => Aliases.ContainsKey(n.Trim())))
            names = NormalizeForValidation(names);

        var modifiers = names.Where(n => n is "Ctrl" or "Win" or "Alt" or "Shift").ToList();
        var others = names.Except(modifiers).ToList();
        if (others.Count > 1)
            return "보조키가 아닌 키는 하나만 쓸 수 있습니다.";
        if (others.Count == 0)
        {
            if (modifiers.Count < 2)
                return $"보조키를 두 개 이상 함께 누르거나, 보조키와 다른 키 하나를 함께 눌러 주세요 (예: {c.Ctrl}+{c.Win}, {c.Alt}+Caps Lock).";
            return c.ModifierConflict(string.Join("+", modifiers.Order(StringComparer.Ordinal)));
        }
        var key = others[0];
        if (string.Equals(key, "Esc", StringComparison.OrdinalIgnoreCase))
            return "Esc는 녹음 취소 키라 쓸 수 없습니다.";
        if (c.IsReserved(string.Join("+", modifiers.Append(key))))
        {
            var display = string.Join("+", modifiers.Select(c.ModifierName).Append(DisplayName(key, c)));
            return $"{display}는 {c.OsName}가 쓰는 단축키라 쓸 수 없습니다.";
        }
        if (IsF13To24(key)) return null;
        if (!modifiers.Any(m => m is "Ctrl" or "Win" or "Alt"))
            return modifiers.Count == 0
                ? $"이 키는 {c.Ctrl}·{c.Win}·{c.Alt} 중 하나 이상과 함께 눌러 주세요 (단독으로는 F13~F24만 쓸 수 있습니다)."
                : $"{c.Shift}만 붙이면 대문자 입력이 막힙니다. {c.Ctrl}·{c.Win}·{c.Alt} 중 하나 이상과 함께 눌러 주세요.";
        return null;
    }

    private static List<string> NormalizeForValidation(IReadOnlyList<string> names)
    {
        var modifierKeys = new List<int>();
        var others = new List<string>();
        foreach (var name in names)
        {
            if (Names.TryGetValue(StandardName(name.Trim()), out var group))
                modifierKeys.Add(group[0]);
            else
                others.Add(name.Trim());
        }
        return [.. NamesFor(modifierKeys), .. others];
    }

    private static bool IsF13To24(string name) =>
        name.Length >= 3 && name[0] == 'F' && int.TryParse(name[1..], out int f) && f is >= 13 and <= 24;

    private static bool IsModifier(int vk) =>
        vk is VK_LCONTROL or VK_RCONTROL or VK_LWIN or VK_RWIN or VK_LMENU or VK_RMENU or VK_LSHIFT or VK_RSHIFT or 0x10 or 0x11 or 0x12;
}
