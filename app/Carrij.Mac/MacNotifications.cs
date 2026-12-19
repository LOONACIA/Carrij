using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Carrij.Mac.MacNative;

namespace Carrij.Mac;

/// <summary>
/// 알림 센터에 알림을 띄운다 (Windows의 트레이 풍선에 해당). 앱 번들(번들 ID)로 실행할 때만 된다.
/// 앱을 시작할 때(<see cref="RequestAuthorization"/>) macOS가 허용을 묻는다. 거부했으면 조용히 넘어간다 (로그에는 남는다).
/// </summary>
public static unsafe partial class MacNotifications
{
    private static readonly Lock Gate = new();
    private static nint _center;
    private static bool _asked;

    public static bool IsAvailable
    {
        get
        {
            using var pool = new Pool();
            return Send(Send(Class("NSBundle"), Sel("mainBundle")), Sel("bundleIdentifier")) != 0;
        }
    }

    /// <summary>아직 정하지 않았으면 macOS가 알림 허용을 묻는다 (앱 시작 때). 이미 정했으면 묻지 않는다.</summary>
    public static void RequestAuthorization()
    {
        if (!IsAvailable) return;
        lock (Gate)
        {
            using var pool = new Pool();
            Prepare();
        }
    }

    // Gate 안에서 부른다
    private static void Prepare()
    {
        if (_center == 0)
        {
            _ = NativeLibrary.Load("/System/Library/Frameworks/UserNotifications.framework/UserNotifications");
            _center = Send(Send(Class("UNUserNotificationCenter"), Sel("currentNotificationCenter")), Sel("retain"));
        }
        if (!_asked)
        {
            _asked = true;
            Authorize(_center, Sel("requestAuthorizationWithOptions:completionHandler:"), 1 << 2 /* alert */, Completion.Block);
        }
    }

    public static void Show(string title, string text)
    {
        if (!IsAvailable) return;
        lock (Gate)
        {
            using var pool = new Pool();
            Prepare();
            var content = Send(Send(Class("UNMutableNotificationContent"), Sel("alloc")), Sel("init"));
            Add(content, Sel("setTitle:"), String(title));
            Add(content, Sel("setBody:"), String(text));
            var id = String(Guid.NewGuid().ToString());
            var request = Request(Class("UNNotificationRequest"), Sel("requestWithIdentifier:content:trigger:"), id, content, 0);
            Post(_center, Sel("addNotificationRequest:withCompletionHandler:"), request, 0);
            Send(content, Sel("release"));
        }
    }

    // 허용 결과를 받는 전역 블록 (BOOL granted, NSError* error)
    private static class Completion
    {
        internal static readonly nint Block = Create();

        [StructLayout(LayoutKind.Sequential)]
        private struct Literal
        {
            internal nint Isa;
            internal int Flags, Reserved;
            internal delegate* unmanaged<nint, byte, nint, void> Invoke;
            internal nint Descriptor;
        }

        private static nint Create()
        {
            var descriptor = (nint*)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(Completion), 2 * sizeof(nint));
            descriptor[0] = 0;
            descriptor[1] = sizeof(Literal);
            var block = (Literal*)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(Completion), sizeof(Literal));
            *block = new Literal
            {
                Isa = NativeLibrary.GetExport(NativeLibrary.Load("/usr/lib/libSystem.B.dylib"), "_NSConcreteGlobalBlock"),
                Flags = 1 << 28, // BLOCK_IS_GLOBAL
                Invoke = &Done,
                Descriptor = (nint)descriptor
            };
            return (nint)block;
        }

        [UnmanagedCallersOnly]
        private static void Done(nint block, byte granted, nint error)
        {
            if (granted == 0) Log.Info("알림 권한 없음: 알림은 로그에만 남는다");
        }
    }

    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial void Authorize(nint receiver, nint selector, nint options, nint block);
    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial nint Request(nint receiver, nint selector, nint id, nint content, nint trigger);
    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial void Post(nint receiver, nint selector, nint request, nint completion);
}
