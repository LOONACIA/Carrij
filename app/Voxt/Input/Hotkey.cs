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
}
