using System.Runtime.InteropServices;
using Voxt.Output;
using static Voxt.Mac.MacNative;

namespace Voxt.Mac;

public sealed partial class MacPaster(string? pasteboardName = null) : ITextOutput
{
    private readonly MacClipboard _clipboard = new(pasteboardName);
    private static readonly int[] Modifiers = [0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C];
    private static readonly PasteResult Failure = new(PasteOutcome.Failed, "클립보드를 열 수 없습니다");

    public async Task<PasteResult> PasteAsync(string text, PasteSettings settings)
    {
        PasteResult Copy(string message) => _clipboard.Put(text, false, out _)
            ? new(PasteOutcome.CopiedOnly, message) : Failure;

        if (!settings.AutoPaste) return Copy("클립보드에 복사함");
        if (Blocked() is { } reason) return Copy(reason);

        long deadline = Environment.TickCount64 + settings.ModifierReleaseTimeoutMs;
        while (Modifiers.Any(MacKeyboardHook.IsPhysicallyDown))
        {
            if (Environment.TickCount64 > deadline) return Copy("키가 눌려 있어 클립보드에 복사함");
            await Task.Delay(15);
        }

        if (!_clipboard.Put(text, settings.RestoreClipboard, out var backup)) return Failure;
        if (Blocked() is { } blocked) return new(PasteOutcome.CopiedOnly, blocked);
        if (pasteboardName != null || Modifiers.Any(MacKeyboardHook.IsPhysicallyDown) || !SendPaste())
            return new(PasteOutcome.CopiedOnly, "클립보드에 복사함 (⌘V로 붙여넣기)");
        if (backup != null)
        {
            await Task.Delay(settings.RestoreDelayMs);
            _clipboard.Restore(backup);
        }
        return new(PasteOutcome.Pasted, "붙여넣음");
    }

    private static string? Blocked()
    {
        if (!MacPermissions.CanPost) return "키 입력 보내기 권한이 없어 클립보드에 복사함 (⌘V로 붙여넣기)";
        if (IsSecureEventInputEnabled() != 0) return "보안 입력 중이라 클립보드에 복사함 (⌘V로 붙여넣기)";
        if (!MacClipboard.HasFrontmostApp()) return "입력할 창이 없어 클립보드에 복사함";
        return null;
    }

    private static bool SendPaste()
    {
        var down = CGEventCreateKeyboardEvent(0, 9, 1);
        var up = CGEventCreateKeyboardEvent(0, 9, 0);
        try
        {
            if (down == 0 || up == 0) return false;
            foreach (var key in new[] { down, up })
            {
                CGEventSetFlags(key, 1UL << 20); // Command
                CGEventSetIntegerValueField(key, UserData, Marker);
                CGEventPost(0, key);
            }
            return true;
        }
        finally
        {
            if (down != 0) CFRelease(down);
            if (up != 0) CFRelease(up);
        }
    }

    [LibraryImport("/System/Library/Frameworks/Carbon.framework/Carbon")]
    private static partial byte IsSecureEventInputEnabled();
    [LibraryImport(CG)] private static partial nint CGEventCreateKeyboardEvent(nint source, ushort code, byte down);
    [LibraryImport(CG)] private static partial void CGEventSetFlags(nint key, ulong flags);
    [LibraryImport(CG)] private static partial void CGEventSetIntegerValueField(nint key, int field, long value);
    [LibraryImport(CG)] private static partial void CGEventPost(int location, nint key);
}
