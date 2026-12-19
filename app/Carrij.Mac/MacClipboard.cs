using System.Runtime.InteropServices;
using Carrij.Presentation;
using static Carrij.Mac.MacNative;

namespace Carrij.Mac;

public sealed class MacClipboard(string? pasteboardName = null) : IClipboard
{
    private static readonly nint AppKit = NativeLibrary.Load("/System/Library/Frameworks/AppKit.framework/AppKit");
    private const string TextType = "public.utf8-plain-text";
    private static readonly string[] Formats =
        [TextType, "public.utf16-plain-text", "public.rtf", "public.html", "public.png", "public.tiff", "public.jpeg", "public.file-url", "public.url"];

    internal static bool HasFrontmostApp()
    {
        using var pool = new Pool();
        _ = AppKit;
        return Send(Send(Class("NSWorkspace"), Sel("sharedWorkspace")), Sel("frontmostApplication")) != 0;
    }

    private nint Board()
    {
        _ = AppKit;
        var type = Class("NSPasteboard");
        return pasteboardName is null ? Send(type, Sel("generalPasteboard"))
            : Send(type, Sel("pasteboardWithName:"), String(pasteboardName));
    }

    public bool TrySetText(string text)
    {
        using var pool = new Pool();
        var board = Board();
        if (board == 0) return false;
        var value = String(text);
        Send(board, Sel("clearContents"));
        return BoolMessage(board, Sel("setString:forType:"), value, String(TextType)) != 0;
    }

    private static bool MarkTransient(nint item) =>
        BoolMessage(item, Sel("setString:forType:"), String(""), String("org.nspasteboard.TransientType")) != 0;

    internal sealed record Backup(nint Sequence, List<Dictionary<string, byte[]>> Items);

    internal bool Put(string text, bool restore, out Backup? backup)
    {
        using var pool = new Pool();
        backup = null;
        var board = Board();
        if (board == 0) return false;
        var item = NewItem();
        if (BoolMessage(item, Sel("setString:forType:"), String(text), String(TextType)) == 0) return false;
        if (!MarkTransient(item)) return false;
        var token = String(Guid.NewGuid().ToString("N"));
        var marker = String("app.carrij.clipboard-owner");
        if (BoolMessage(item, Sel("setString:forType:"), token, marker) == 0) return false;
        var items = Send(Class("NSArray"), Sel("arrayWithObject:"), item);
        var before = Send(board, Sel("changeCount"));
        var saved = restore ? Capture(board) : null;
        if (restore && Send(board, Sel("changeCount")) != before) return false;
        // CurrentHostOnly. 다른 앱이 소유권을 가져간 뒤의 번호를 우리 번호로 쓰지 않는다.
        Send(board, Sel("prepareForNewContentsWithOptions:"), 1);
        if (BoolMessage(board, Sel("writeObjects:"), items) == 0) return false;
        var sequence = Send(board, Sel("changeCount"));
        var owner = Send(board, Sel("stringForType:"), marker);
        if (BoolMessage(token, Sel("isEqualToString:"), owner) == 0 || Send(board, Sel("changeCount")) != sequence)
            return false;
        if (saved != null) backup = new(sequence, saved);
        return true;
    }

    private static nint NewItem() => Send(Send(Class("NSPasteboardItem"), Sel("new")), Sel("autorelease"));

    private static List<Dictionary<string, byte[]>> Capture(nint board)
    {
        List<Dictionary<string, byte[]>> result = [];
        var items = Send(board, Sel("pasteboardItems"));
        var count = Send(items, Sel("count"));
        for (nint i = 0; i < count; i++)
        {
            var item = Send(items, Sel("objectAtIndex:"), i);
            Dictionary<string, byte[]> saved = [];
            foreach (var format in Formats)
            {
                var data = Send(item, Sel("dataForType:"), String(format));
                if (data == 0) continue;
                var size = Send(data, Sel("length"));
                if (size > 256 * 1024 * 1024)
                {
                    Log.Warn($"클립보드 백업 크기 초과: {format}");
                    continue;
                }
                var bytes = new byte[(int)size];
                if (size > 0) Marshal.Copy(Send(data, Sel("bytes")), bytes, 0, bytes.Length);
                saved.Add(format, bytes);
            }
            if (saved.Count > 0) result.Add(saved);
        }
        return result;
    }

    internal unsafe bool Restore(Backup backup)
    {
        using var pool = new Pool();
        var board = Board();
        if (board == 0 || Send(board, Sel("changeCount")) != backup.Sequence) return false;
        var array = Send(Class("NSMutableArray"), Sel("array"));
        foreach (var saved in backup.Items)
        {
            var item = NewItem();
            foreach (var (format, bytes) in saved)
            {
                fixed (byte* p = bytes)
                {
                    var data = Send(Class("NSData"), Sel("dataWithBytes:length:"), (nint)p, bytes.Length);
                    if (BoolMessage(item, Sel("setData:forType:"), data, String(format)) == 0) return false;
                }
            }
            if (!MarkTransient(item)) return false;
            Add(array, Sel("addObject:"), item);
        }
        if (board == 0 || Send(board, Sel("changeCount")) != backup.Sequence) return false;
        Send(board, Sel("prepareForNewContentsWithOptions:"), 1);
        return backup.Items.Count == 0 || BoolMessage(board, Sel("writeObjects:"), array) != 0;
    }
}
