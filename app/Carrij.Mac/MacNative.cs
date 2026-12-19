using System.Runtime.InteropServices;

namespace Carrij.Mac;

public static class MacLanguage
{
    public static string? Preferred()
    {
        nint languages = MacNative.CFLocaleCopyPreferredLanguages();
        if (languages == 0) return null;
        try
        {
            if (MacNative.CFArrayGetCount(languages) == 0) return null;
            return MacNative.ReadString(MacNative.CFArrayGetValueAtIndex(languages, 0));
        }
        finally { MacNative.CFRelease(languages); }
    }
}

internal static partial class MacNative
{
    private const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    internal const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    internal const long Marker = 0x564F5854;
    internal const int UserData = 42;

    // 프레임워크가 내보내는 CFStringRef 전역 변수. 프로세스 수명 동안 유지한다.
    internal static readonly nint DefaultMode = Marshal.ReadIntPtr(
        NativeLibrary.GetExport(NativeLibrary.Load(CF), "kCFRunLoopDefaultMode"));

    [LibraryImport(CF)] internal static partial nint CFLocaleCopyPreferredLanguages();
    [LibraryImport(CF)] internal static partial nint CFArrayGetCount(nint array);
    [LibraryImport(CF)] internal static partial nint CFArrayGetValueAtIndex(nint array, nint index);
    [LibraryImport(CF)] private static partial nint CFStringGetLength(nint str);
    [LibraryImport(CF)] private static unsafe partial byte CFStringGetCString(nint str, byte* buffer, nint size, uint encoding);

    internal static unsafe string? ReadString(nint str)
    {
        if (str == 0) return null;
        const uint Utf8 = 0x08000100;
        var buffer = new byte[checked((int)CFStringGetLength(str) * 3 + 1)];
        fixed (byte* p = buffer)
            return CFStringGetCString(str, p, buffer.Length, Utf8) != 0 ? Marshal.PtrToStringUTF8((nint)p) : null;
    }

    [LibraryImport(CF)] internal static partial nint CFRunLoopGetCurrent();
    [LibraryImport(CF)] internal static partial int CFRunLoopRunInMode(nint mode, double seconds, byte returnAfterSource);
    [LibraryImport(CF)] internal static partial void CFRelease(nint value);
    [LibraryImport(CF)] internal static partial nint CFMachPortCreateRunLoopSource(nint allocator, nint port, nint order);
    [LibraryImport(CF)] internal static partial void CFMachPortInvalidate(nint port);
    [LibraryImport(CF)] internal static partial void CFRunLoopAddSource(nint loop, nint source, nint mode);
    [LibraryImport(CF)] internal static partial void CFRunLoopRemoveSource(nint loop, nint source, nint mode);
    private const string AppServices = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";

    [LibraryImport(AppServices)]
    internal static partial byte AXIsProcessTrusted();

    [LibraryImport(AppServices)]
    private static partial byte AXIsProcessTrustedWithOptions(nint options);

    [LibraryImport(CF)]
    private static unsafe partial nint CFDictionaryCreate(nint allocator, nint* keys, nint* values, nint count, nint keyCallbacks, nint valueCallbacks);

    /// <summary>권한이 없으면 macOS가 허용을 묻게 한다 (시스템 설정 목록에 Carrij가 올라간다). 지금 허용됐는지를 돌려준다.</summary>
    internal static unsafe bool PromptAccessibility()
    {
        var cf = NativeLibrary.Load(CF);
        nint key = Marshal.ReadIntPtr(NativeLibrary.GetExport(NativeLibrary.Load(AppServices), "kAXTrustedCheckOptionPrompt"));
        nint yes = Marshal.ReadIntPtr(NativeLibrary.GetExport(cf, "kCFBooleanTrue"));
        nint options = CFDictionaryCreate(0, &key, &yes, 1,
            NativeLibrary.GetExport(cf, "kCFTypeDictionaryKeyCallBacks"), NativeLibrary.GetExport(cf, "kCFTypeDictionaryValueCallBacks"));
        try { return AXIsProcessTrustedWithOptions(options) != 0; }
        finally { CFRelease(options); }
    }

    internal readonly struct Pool : IDisposable
    {
        private readonly nint _pool;
        public Pool() => _pool = objc_autoreleasePoolPush();
        public void Dispose() => objc_autoreleasePoolPop(_pool);
    }

    [LibraryImport(ObjC)] private static partial nint objc_autoreleasePoolPush();
    [LibraryImport(ObjC)] private static partial void objc_autoreleasePoolPop(nint pool);
    [LibraryImport(ObjC, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint Class(string name);
    [LibraryImport(ObjC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint Sel(string name);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    internal static partial nint Send(nint receiver, nint selector);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    internal static partial nint Send(nint receiver, nint selector, nint arg);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    internal static partial nint Send(nint receiver, nint selector, nint arg, nint length);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    internal static partial byte BoolMessage(nint receiver, nint selector, nint arg);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    internal static partial byte BoolMessage(nint receiver, nint selector, nint arg, nint type);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    internal static partial void Add(nint receiver, nint selector, nint arg);

    internal static unsafe nint String(string value)
    {
        fixed (char* p = value)
            return Send(Class("NSString"), Sel("stringWithCharacters:length:"), (nint)p, value.Length);
    }
}
