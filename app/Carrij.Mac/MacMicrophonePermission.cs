using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Carrij.Mac.MacNative;

namespace Carrij.Mac;

public static unsafe partial class MacMicrophonePermission
{
    private static readonly nint AVFoundation = NativeLibrary.Load("/System/Library/Frameworks/AVFoundation.framework/AVFoundation");
    private static readonly Lock Gate = new();
    private static TaskCompletionSource<bool>? _pending;

    private static nint Device
    {
        get
        {
            _ = AVFoundation;
            return Class("AVCaptureDevice");
        }
    }

    internal static nint Status()
    {
        using var pool = new Pool();
        return Send(Device, Sel("authorizationStatusForMediaType:"), String("soun"));
    }

    /// <summary>사용자가 녹음이나 마이크 테스트를 시작할 때 호출한다. 미결정일 때만 macOS에 요청한다.</summary>
    public static Task<bool> RequestAsync()
    {
        lock (Gate)
        {
            if (_pending != null) return _pending.Task;
            var status = Status();
            if (status != 0) return Task.FromResult(status == 3);

            using var pool = new Pool();
            var request = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending = request;
            try
            {
                Request(Device, Sel("requestAccessForMediaType:completionHandler:"), String("soun"), Completion.Block);
            }
            catch
            {
                _pending = null;
                throw;
            }
            return request.Task;
        }
    }

    // Objective-C 전역 블록 ABI. 캡처가 없고 콜백과 descriptor는 타입과 수명이 같다.
    private static class Completion
    {
        internal static readonly nint Block = Create();

        [StructLayout(LayoutKind.Sequential)]
        private struct Literal
        {
            internal nint Isa;
            internal int Flags, Reserved;
            internal delegate* unmanaged<nint, byte, void> Invoke;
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
                Invoke = &Complete,
                Descriptor = (nint)descriptor
            };
            return (nint)block;
        }

        [UnmanagedCallersOnly]
        private static void Complete(nint block, byte granted)
        {
            lock (Gate)
            {
                _pending?.TrySetResult(granted != 0);
                _pending = null;
            }
        }
    }

    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial void Request(nint receiver, nint selector, nint media, nint completion);
}
