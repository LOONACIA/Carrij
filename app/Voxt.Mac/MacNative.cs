using System.Runtime.InteropServices;

namespace Voxt.Mac;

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

    [LibraryImport(CF)] internal static partial nint CFRunLoopGetCurrent();
    [LibraryImport(CF)] internal static partial int CFRunLoopRunInMode(nint mode, double seconds, byte returnAfterSource);
    [LibraryImport(CF)] internal static partial void CFRelease(nint value);
    [LibraryImport(CF)] internal static partial nint CFMachPortCreateRunLoopSource(nint allocator, nint port, nint order);
    [LibraryImport(CF)] internal static partial void CFMachPortInvalidate(nint port);
    [LibraryImport(CF)] internal static partial void CFRunLoopAddSource(nint loop, nint source, nint mode);
    [LibraryImport(CF)] internal static partial void CFRunLoopRemoveSource(nint loop, nint source, nint mode);
    [LibraryImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
    internal static partial byte AXIsProcessTrusted();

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
