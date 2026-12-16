using System.Globalization;

namespace Voxt.Input;

/// <summary>
/// 단축키 조합. 각 그룹에서 키가 하나 이상 눌리면 조합이 성립한다.
/// 예: ["Ctrl", "Win"] → {LCtrl, RCtrl} + {LWin, RWin}
/// </summary>
internal sealed class Hotkey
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

    public int[][] Groups { get; }
    public string Display { get; }

    /// <summary>Win이나 Alt를 단독으로 뗐을 때 시작 메뉴·메뉴 막대가 열리는 것을 막아야 하는지.</summary>
    public bool NeedsMenuMask { get; }

    private Hotkey(int[][] groups, string display)
    {
        Groups = groups;
        Display = display;
        NeedsMenuMask = groups.Any(g => g.Any(k => k is VK_LWIN or VK_RWIN or VK_LMENU or VK_RMENU));
    }

    public static Hotkey Default => Parse(["Ctrl", "Win"]);

    /// <summary>키 이름: Ctrl, Win, Alt, Shift(좌우 구분은 L/R 접두사), F1~F24, 또는 0x로 시작하는 가상 키 코드.</summary>
    public static Hotkey Parse(IReadOnlyList<string> keys)
    {
        if (keys.Count == 0) throw new FormatException("단축키가 비어 있습니다.");
        var groups = new List<int[]>();
        foreach (var raw in keys)
        {
            var name = raw.Trim();
            if (Names.TryGetValue(name, out var vks))
                groups.Add(vks);
            else if (name.Length >= 2 && (name[0] is 'F' or 'f') && int.TryParse(name[1..], out int f) && f is >= 1 and <= 24)
                groups.Add([0x70 + f - 1]);
            else if (name.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                     && int.TryParse(name[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int vk) && vk is > 0 and < 0xFF)
                groups.Add([vk]);
            else
                throw new FormatException($"알 수 없는 키 이름: {raw}");
        }
        return new Hotkey([.. groups], string.Join("+", keys.Select(k => k.Trim())));
    }

    /// <summary>설정 창에서 입력한 가상 키들을 키 이름으로 바꾼다. 좌우 수정키는 구분하지 않는다 (예: 오른쪽 Ctrl → Ctrl).</summary>
    public static List<string> NamesFor(IEnumerable<int> vks)
    {
        var names = new List<string>();
        void Add(string name)
        {
            if (!names.Contains(name)) names.Add(name);
        }
        var keys = vks.ToList();
        // 수정키는 늘 같은 순서로
        if (keys.Any(k => k is VK_LCONTROL or VK_RCONTROL or 0x11)) Add("Ctrl");
        if (keys.Any(k => k is VK_LWIN or VK_RWIN)) Add("Win");
        if (keys.Any(k => k is VK_LMENU or VK_RMENU or 0x12)) Add("Alt");
        if (keys.Any(k => k is VK_LSHIFT or VK_RSHIFT or 0x10)) Add("Shift");
        foreach (var vk in keys.Where(k => !IsModifier(k)))
            Add(vk is >= 0x70 and <= 0x87 ? $"F{vk - 0x70 + 1}" : $"0x{vk:X2}");
        return names;
    }

    /// <summary>
    /// 설정 창에서 쓸 수 있는 조합인지. 수정키(Ctrl·Win·Alt·Shift) 두 개 이상, 또는 F13~F24 하나(수정키와 함께도 가능).
    /// 그 밖의 키는 단축키로 쓰면 입력하던 앱에도 그 키가 전달되므로 받지 않는다 (settings.json에서는 지정 가능).
    /// </summary>
    /// <returns>쓸 수 없으면 그 이유, 쓸 수 있으면 null.</returns>
    public static string? ValidateForSettings(IReadOnlyList<string> names)
    {
        var modifiers = names.Where(n => n is "Ctrl" or "Win" or "Alt" or "Shift").ToList();
        var others = names.Except(modifiers).ToList();
        if (others.Count > 1 || others.Any(o => !IsF13To24(o)))
            return "Ctrl·Win·Alt·Shift 조합이나 F13~F24만 쓸 수 있습니다. 다른 키는 입력하던 앱에도 전달됩니다.";
        if (others.Count == 0 && modifiers.Count < 2)
            return "수정키를 두 개 이상 함께 눌러 주세요 (예: Ctrl+Win).";
        if (others.Count == 0 && modifiers.Count == 2 && modifiers.Contains("Alt") && modifiers.Contains("Shift"))
            return "Alt+Shift는 Windows의 입력 언어 전환 단축키와 겹칩니다.";
        return null;
    }

    private static bool IsF13To24(string name) =>
        name.Length >= 3 && name[0] == 'F' && int.TryParse(name[1..], out int f) && f is >= 13 and <= 24;

    private static bool IsModifier(int vk) =>
        vk is VK_LCONTROL or VK_RCONTROL or VK_LWIN or VK_RWIN or VK_LMENU or VK_RMENU or VK_LSHIFT or VK_RSHIFT or 0x10 or 0x11 or 0x12;
}
