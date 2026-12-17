using System.Runtime.InteropServices;
using Voxt.Input;
using static Voxt.Mac.MacNative;

namespace Voxt.Mac;

public sealed partial class MacKeyboardHook(HotkeyStateMachine machine, Action<HotkeyAction, string?> onAction) : IHotkeySource
{
    private const uint Down = 10, Up = 11, FlagsChanged = 12;
    private static readonly Dictionary<int, ushort> Codes = Enumerable.Range(0, 128)
        .Where(i => MacKeyCodes.ToVoxt(i).HasValue)
        .ToDictionary(i => MacKeyCodes.ToVoxt(i)!.Value, i => (ushort)i);

    private sealed record Session(HotkeyCapture Capture, Action<IReadOnlyList<int>> Progress, Action<IReadOnlyList<int>?> Done);
    private readonly Lock _gate = new();
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Thread? _thread;
    private volatile bool _disposed;
    private nint _tap;
    private Session? _session;
    private bool _capsHeld;
    private readonly Queue<Action> _notifications = new();
    private Task? _drain;
    private Thread? _notifying;

    // CombinedSessionState: 원격 데스크톱·키보드 공유 앱이 넣은 키도 눌린 것으로 본다.
    // HIDSystemState(1)는 실제 키보드만 보므로 원격으로 누른 보조키를 "놓친 키"로 지워 조합이 만들어지지 않았다
    public static bool IsPhysicallyDown(int vk) =>
        Codes.TryGetValue(vk, out var code) && CGEventSourceKeyState(0, code) != 0;

    public void Start()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            // 키 입력이 하나도 오지 않는 훅을 조용히 켜 두지 않는다 (권한은 앱을 다시 실행해야 반영된다)
            if (!MacPermissions.EnsureKeyboard()) throw new InvalidOperationException(MacPermissions.KeyboardGuide);
            if (_thread != null) throw new InvalidOperationException("단축키 훅이 이미 시작됐습니다.");
            _thread = new Thread(Run) { IsBackground = true, Name = "voxt-keyboard-hook" };
            _thread.Start();
        }
        _ready.Task.GetAwaiter().GetResult();
    }

    public void BeginCapture(Action<IReadOnlyList<int>> onProgress, Action<IReadOnlyList<int>?> onDone)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var previous = _session;
            _session = new(new(), onProgress, onDone);
            if (previous != null) Enqueue(() => previous.Done(null));
        }
    }

    public void CancelCapture()
    {
        lock (_gate)
        {
            if (_session is not { } session) return;
            _session = null;
            machine.Reset();
            Enqueue(() => session.Done(null));
        }
    }

    public void Reinstall()
    {
        lock (_gate)
        {
            if (!_disposed && _tap != 0) CGEventTapEnable(_tap, 1);
        }
    }

    private void Run()
    {
        using var pool = new Pool();
        var loop = CFRunLoopGetCurrent();
        TapCallback callback = Callback;
        nint source = 0, tap = 0;
        try
        {
            const ulong mask = (1UL << (int)Down) | (1UL << (int)Up) | (1UL << (int)FlagsChanged);
            tap = CGEventTapCreate(1, 0, 0, mask, Marshal.GetFunctionPointerForDelegate(callback), 0);
            if (tap == 0) throw new InvalidOperationException(MacPermissions.KeyboardGuide);
            source = CFMachPortCreateRunLoopSource(0, tap, 0);
            if (source == 0) throw new InvalidOperationException("단축키 훅을 설치하지 못했습니다.");
            CFRunLoopAddSource(loop, source, DefaultMode);
            lock (_gate) _tap = tap;
            _ready.SetResult();
            while (!_disposed)
            {
                CFRunLoopRunInMode(DefaultMode, _capsHeld ? 0.01 : 0.1, 1);
                // 일부 환경에서는 Caps Lock을 뗄 때 flagsChanged가 오지 않는다.
                if (_capsHeld && CGEventSourceKeyState(0, 0x39) == 0)
                {
                    lock (_gate)
                    {
                        _capsHeld = false;
                        if (!_disposed) Handle(MacKeyCodes.ToVoxt(0x39)!.Value, false);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            if (!_ready.TrySetException(ex)) Log.Error("단축키 훅 오류", ex);
        }
        finally
        {
            lock (_gate) _tap = 0;
            if (source != 0)
            {
                CFRunLoopRemoveSource(loop, source, DefaultMode);
                CFRelease(source);
            }
            if (tap != 0)
            {
                CFMachPortInvalidate(tap);
                CFRelease(tap);
            }
            GC.KeepAlive(callback);
        }
    }

    private nint Callback(nint proxy, uint type, nint key, nint context)
    {
        try
        {
            lock (_gate)
            {
                if (_disposed) return key;
                if (type is 0xFFFFFFFE or 0xFFFFFFFF)
                {
                    _capsHeld = false;
                    machine.Reset();
                    Reinstall();
                    CancelCapture();
                    return key;
                }
                if (CGEventGetIntegerValueField(key, UserData) == Marker) return key;
                int code = (int)CGEventGetIntegerValueField(key, 9);
                var vk = MacKeyCodes.ToVoxt(code);
                if (_session != null && !vk.HasValue) return key;
                bool down = type == Down || (type == FlagsChanged && ModifierDown(code,
                    CGEventGetFlags(key), code == 0x39 && CGEventSourceKeyState(0, 0x39) != 0));
                if (code == 0x39) _capsHeld = down;
                // 표에 없는 키도 홀드 중 다른 키로 처리하되 설정 가능한 코드와 겹치지 않는다.
                return Handle(vk ?? (256 + code), down) ? 0 : key;
            }
        }
        catch (Exception ex)
        {
            ThreadPool.QueueUserWorkItem(_ => Log.Error("단축키 처리 오류", ex));
            return key;
        }
    }

    // 양쪽을 누른 뒤 한쪽만 떼면 공통 플래그는 계속 켜져 있다 (IOLLEvent.h).
    internal static bool ModifierDown(int code, ulong flags, bool capsHeld)
    {
        if (code == 0x39) return capsHeld;
        (ulong side, ulong pair, ulong common) = code switch
        {
            0x36 => (0x10UL, 0x18UL, 1UL << 20),
            0x37 => (0x08UL, 0x18UL, 1UL << 20),
            0x38 => (0x02UL, 0x06UL, 1UL << 17),
            0x3C => (0x04UL, 0x06UL, 1UL << 17),
            0x3A => (0x20UL, 0x60UL, 1UL << 19),
            0x3D => (0x40UL, 0x60UL, 1UL << 19),
            0x3B => (0x01UL, 0x2001UL, 1UL << 18),
            0x3E => (0x2000UL, 0x2001UL, 1UL << 18),
            0x3F => (0UL, 0UL, 1UL << 23), // Fn
            _ => (0UL, 0UL, 0UL)
        };
        return (flags & ((flags & pair) != 0 ? side : common)) != 0;
    }

    private bool Handle(int vk, bool down)
    {
        if (_session is { } session)
        {
            var capture = session.Capture.OnKey(vk, down);
            if (capture.Step == CaptureStep.Progress)
            {
                if (capture.Swallow)
                {
                    var combo = session.Capture.Combo.ToArray();
                    Enqueue(() => session.Progress(combo));
                }
            }
            else
            {
                _session = null;
                machine.Reset();
                var combo = capture.Step == CaptureStep.Completed ? session.Capture.Combo.ToArray() : null;
                Enqueue(() => session.Done(combo));
            }
            return capture.Swallow;
        }

        var result = machine.OnKey(vk, down, Environment.TickCount64);
        if (result.Action != HotkeyAction.None) Enqueue(() => onAction(result.Action, result.Reason));
        else if (result.Reason is { } reason) ThreadPool.QueueUserWorkItem(_ => Log.Info(reason));
        return result.Swallow;
    }

    // _gate 안에서 순서만 정한다. 탭은 구독자의 처리를 기다리지 않는다.
    private void Enqueue(Action notify)
    {
        _notifications.Enqueue(notify);
        _drain ??= Task.Run(Drain);
    }

    private void Drain()
    {
        while (true)
        {
            Action notify;
            lock (_gate)
            {
                if (!_notifications.TryDequeue(out notify!))
                {
                    _notifying = null;
                    _drain = null;
                    return;
                }
                _notifying = Thread.CurrentThread;
            }
            try { notify(); }
            catch (Exception ex) { Log.Error("단축키 알림 오류", ex); }
        }
    }

    public void Dispose()
    {
        Thread? thread;
        Task? drain;
        lock (_gate)
        {
            _disposed = true;
            _session = null;
            _notifications.Clear();
            thread = _thread;
            drain = _notifying == Thread.CurrentThread ? null : _drain;
        }
        if (thread != Thread.CurrentThread) thread?.Join();
        drain?.GetAwaiter().GetResult();
    }

    private delegate nint TapCallback(nint proxy, uint type, nint key, nint context);
    [LibraryImport(CG)] private static partial nint CGEventTapCreate(int location, int placement, int options, ulong mask, nint callback, nint context);
    [LibraryImport(CG)] private static partial void CGEventTapEnable(nint tap, byte enable);
    [LibraryImport(CG)] private static partial long CGEventGetIntegerValueField(nint key, int field);
    [LibraryImport(CG)] private static partial ulong CGEventGetFlags(nint key);
    [LibraryImport(CG)] private static partial byte CGEventSourceKeyState(int state, ushort code);
}
