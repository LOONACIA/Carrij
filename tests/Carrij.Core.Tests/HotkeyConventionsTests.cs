using Carrij.Input;

namespace Carrij.Tests;

public class HotkeyConventionsTests
{
    [Fact]
    public void SettingsKeepTheSameKeyGroupsAndStandardNamesAcrossPlatforms()
    {
        (string[] Names, int[][] Groups, string[] Standard)[] cases =
        [
            (["Ctrl", "Win"], [[0xA2, 0xA3], [0x5B, 0x5C]], ["Ctrl", "Win"]),
            (["cOnTrOl", "CmD"], [[0xA2, 0xA3], [0x5B, 0x5C]], ["Ctrl", "Win"]),
            (["Option", "CapsLock"], [[0xA4, 0xA5], [0x14]], ["Alt", "CapsLock"]),
            (["Shift", "command", "oPT", "a"], [[0xA0, 0xA1], [0x5B, 0x5C], [0xA4, 0xA5], [0x41]], ["Win", "Alt", "Shift", "A"]),
            (["LCmd", "rOption"], [[0x5B], [0xA5]], ["Win", "Alt"]),
            (["RCmd", "LOption"], [[0x5C], [0xA4]], ["Win", "Alt"]),
            (["LCommand", "RAlt"], [[0x5B], [0xA5]], ["Win", "Alt"]),
            (["LCtrl", "RCommand"], [[0xA2], [0x5C]], ["Ctrl", "Win"]),
        ];

        foreach (var (names, groups, standard) in cases)
        foreach (var conventions in new[] { PlatformConventions.Windows, PlatformConventions.MacOS })
        {
            var parsed = Hotkey.Parse(names, conventions);
            Assert.Equal(groups, parsed.Groups);
            Assert.Equal(standard, Hotkey.NamesFor(parsed.Groups.SelectMany(group => group)));
        }
    }
}
