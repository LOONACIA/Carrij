using System.Runtime.InteropServices;

namespace Carrij.Server;

// InvariantGlobalization에서는 CurrentUICulture.Name이 비어 있다.
internal static partial class SystemLanguage
{
    public static string Preferred()
    {
        if (OperatingSystem.IsWindows())
            return (GetUserDefaultUILanguage() & 0x3ff) == 0x12 ? "ko" : "en";
        if (!OperatingSystem.IsMacOS()) return "en";

        nint languages = CFLocaleCopyPreferredLanguages();
        if (languages == 0) return "en";
        try
        {
            if (CFArrayGetCount(languages) == 0) return "en";
            var first = CFArrayGetValueAtIndex(languages, 0);
            if (first == 0 || CFStringGetLength(first) < 2) return "en";
            return CFStringGetCharacterAtIndex(first, 0) is 'k' or 'K'
                && CFStringGetCharacterAtIndex(first, 1) is 'o' or 'O' ? "ko" : "en";
        }
        finally { CFRelease(languages); }
    }

    [LibraryImport("kernel32.dll")] private static partial ushort GetUserDefaultUILanguage();

    private const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    [LibraryImport(CF)] private static partial nint CFLocaleCopyPreferredLanguages();
    [LibraryImport(CF)] private static partial nint CFArrayGetCount(nint array);
    [LibraryImport(CF)] private static partial nint CFArrayGetValueAtIndex(nint array, nint index);
    [LibraryImport(CF)] private static partial nint CFStringGetLength(nint str);
    [LibraryImport(CF)] private static partial ushort CFStringGetCharacterAtIndex(nint str, nint index);
    [LibraryImport(CF)] private static partial void CFRelease(nint value);
}
