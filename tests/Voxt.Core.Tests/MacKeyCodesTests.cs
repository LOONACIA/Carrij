using Voxt.Input;

namespace Voxt.Tests;

public class MacKeyCodesTests
{
    [Fact]
    public void MacKeysMapToDistinctVoxtCodesThatRoundTripThroughKeyNames()
    {
        Assert.Equal(0x41, MacKeyCodes.ToVoxt(0x00)); // kVK_ANSI_A
        Assert.Equal(0x5B, MacKeyCodes.ToVoxt(0x37)); // kVK_Command
        Assert.Equal(0xA5, MacKeyCodes.ToVoxt(0x3D)); // kVK_RightOption
        Assert.Equal(0x7C, MacKeyCodes.ToVoxt(0x69)); // kVK_F13
        Assert.Equal(0x2E, MacKeyCodes.ToVoxt(0x75)); // kVK_ForwardDelete

        var seen = new HashSet<int>();
        for (int mac = 0; mac <= ushort.MaxValue; mac++)
        {
            if (MacKeyCodes.ToVoxt(mac) is not int code) continue;

            Assert.True(seen.Add(code), $"Mac 0x{mac:X2} → voxt 0x{code:X2} 중복");
            var name = Assert.Single(Hotkey.NamesFor([code]));
            Assert.False(name.StartsWith("0x", StringComparison.Ordinal));
            Assert.Contains(code, Assert.Single(Hotkey.Parse([name]).Groups));
        }
    }
}
