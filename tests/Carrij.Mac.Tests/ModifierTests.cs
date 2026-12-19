namespace Carrij.Mac.Tests;

public sealed class ModifierTests
{
    [Fact]
    public void CapsLockFollowsPhysicalKeyRegardlessOfLockState()
    {
        if (!OperatingSystem.IsMacOS()) return;
        foreach (ulong flags in new[] { 0UL, 0x10000UL })
        {
            Assert.True(MacKeyboardHook.ModifierDown(0x39, flags, true));
            Assert.False(MacKeyboardHook.ModifierDown(0x39, flags, false));
        }
    }

    [Fact]
    public void ReleasingOneSideWhileHoldingTheOther()
    {
        if (!OperatingSystem.IsMacOS()) return;
        foreach (var (left, right, leftFlags, rightFlags) in new[]
        {
            (0x37, 0x36, 0x100008UL, 0x100010UL),
            (0x38, 0x3C, 0x020002UL, 0x020004UL),
            (0x3A, 0x3D, 0x080020UL, 0x080040UL),
            (0x3B, 0x3E, 0x040001UL, 0x042000UL)
        })
        {
            Assert.True(MacKeyboardHook.ModifierDown(left, leftFlags, false));
            Assert.True(MacKeyboardHook.ModifierDown(right, rightFlags, false));
            Assert.False(MacKeyboardHook.ModifierDown(left, rightFlags, false));
            Assert.False(MacKeyboardHook.ModifierDown(right, leftFlags, false));
        }
    }
}
