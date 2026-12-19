using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Carrij.Mac.MacNative;

namespace Carrij.Mac;

/// <summary>
/// 잠자기·화면 잠금·사용자 전환을 알린다 (Windows의 PowerModeChanged·SessionSwitch에 해당).
/// 알림은 메인 스레드(앱의 실행 루프)에서 온다.
/// </summary>
public static unsafe partial class MacSystemEvents
{
    private static readonly Lock Gate = new();
    private static readonly List<(nint Center, nint Observer)> Observers = [];
    private static Action<bool>? _handler;

    /// <summary>시작한다. <paramref name="onChange"/>는 멈출 때 true, 다시 쓸 수 있게 되면 false.</summary>
    public static void Start(Action<bool> onChange)
    {
        lock (Gate)
        {
            if (_handler != null) throw new InvalidOperationException("이미 시작했습니다.");
            _handler = onChange;
            using var pool = new Pool();
            _ = NativeLibrary.Load("/System/Library/Frameworks/AppKit.framework/AppKit");
            var workspace = Send(Send(Class("NSWorkspace"), Sel("sharedWorkspace")), Sel("notificationCenter"));
            foreach (var name in new[]
                     {
                         "NSWorkspaceWillSleepNotification", "NSWorkspaceDidWakeNotification",
                         "NSWorkspaceSessionDidResignActiveNotification", "NSWorkspaceSessionDidBecomeActiveNotification"
                     })
                Observe(workspace, String(name));
            var distributed = Send(Class("NSDistributedNotificationCenter"), Sel("defaultCenter"));
            Observe(distributed, String("com.apple.screenIsLocked"));
            Observe(distributed, String("com.apple.screenIsUnlocked"));
        }
    }

    public static void Stop()
    {
        lock (Gate)
        {
            using var pool = new Pool();
            foreach (var (center, observer) in Observers)
            {
                Add(center, Sel("removeObserver:"), observer);
                Send(observer, Sel("release"));
            }
            Observers.Clear();
            _handler = null;
        }
    }

    private static void Observe(nint center, nint name)
    {
        var observer = AddObserver(center, Sel("addObserverForName:object:queue:usingBlock:"), name, 0, 0, Callback.Block);
        Observers.Add((center, Send(observer, Sel("retain"))));
    }

    internal static bool? IsSuspending(string name) => name switch
    {
        "NSWorkspaceWillSleepNotification" or "NSWorkspaceSessionDidResignActiveNotification" or "com.apple.screenIsLocked" => true,
        "NSWorkspaceDidWakeNotification" or "NSWorkspaceSessionDidBecomeActiveNotification" or "com.apple.screenIsUnlocked" => false,
        _ => null
    };

    // Objective-C 전역 블록. 캡처가 없어 처리기는 정적 필드로 찾는다.
    private static class Callback
    {
        internal static readonly nint Block = Create();

        [StructLayout(LayoutKind.Sequential)]
        private struct Literal
        {
            internal nint Isa;
            internal int Flags, Reserved;
            internal delegate* unmanaged<nint, nint, void> Invoke;
            internal nint Descriptor;
        }

        private static nint Create()
        {
            var descriptor = (nint*)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(Callback), 2 * sizeof(nint));
            descriptor[0] = 0;
            descriptor[1] = sizeof(Literal);
            var block = (Literal*)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(Callback), sizeof(Literal));
            *block = new Literal
            {
                Isa = NativeLibrary.GetExport(NativeLibrary.Load("/usr/lib/libSystem.B.dylib"), "_NSConcreteGlobalBlock"),
                Flags = 1 << 28, // BLOCK_IS_GLOBAL
                Invoke = &Notify,
                Descriptor = (nint)descriptor
            };
            return (nint)block;
        }

        [UnmanagedCallersOnly]
        private static void Notify(nint block, nint notification)
        {
            try
            {
                var name = Marshal.PtrToStringUTF8(Send(Send(notification, Sel("name")), Sel("UTF8String")));
                if (name is null || IsSuspending(name) is not { } suspending) return;
                Action<bool>? handler;
                lock (Gate) handler = _handler;
                handler?.Invoke(suspending);
            }
            catch (Exception ex)
            {
                Log.Error("시스템 이벤트 처리 실패", ex);
            }
        }
    }

    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial nint AddObserver(nint receiver, nint selector, nint name, nint obj, nint queue, nint block);
}
