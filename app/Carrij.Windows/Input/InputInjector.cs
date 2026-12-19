using System.Runtime.InteropServices;
using Carrij.Native;

namespace Carrij.Input;

/// <summary>SendInput으로 키를 주입한다. 표식(dwExtraInfo)을 붙여 우리 훅이 자기 입력을 무시하게 한다.</summary>
internal static class InputInjector
{
    /// <summary>"CRIJ"</summary>
    public const nuint Marker = 0x4352494A;

    private const ushort VK_CONTROL = 0x11;
    private const ushort VK_V = 0x56;

    /// <summary>할당되지 않은 가상 키. Win/Alt를 누른 사이에 다른 키가 있었던 것으로 만들어 시작 메뉴가 열리지 않게 한다.</summary>
    private const ushort VK_MASK = 0xE8;

    public static bool SendMenuMask() => Send([Key(VK_MASK, false), Key(VK_MASK, true)]);

    public static bool SendCtrlV() => Send([Key(VK_CONTROL, false), Key(VK_V, false), Key(VK_V, true), Key(VK_CONTROL, true)]);

    private static Win32.INPUT Key(ushort vk, bool up) => new()
    {
        type = Win32.INPUT_KEYBOARD,
        U = new Win32.InputUnion
        {
            ki = new Win32.KEYBDINPUT { wVk = vk, dwFlags = up ? Win32.KEYEVENTF_KEYUP : 0, dwExtraInfo = Marker },
        },
    };

    private static bool Send(Win32.INPUT[] inputs) =>
        Win32.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Win32.INPUT>()) == inputs.Length;
}
