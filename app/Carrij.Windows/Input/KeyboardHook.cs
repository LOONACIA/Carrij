using System.ComponentModel;
using System.Runtime.InteropServices;
using Carrij.Native;

namespace Carrij.Input;

/// <summary>
/// 저수준 키보드 훅. 전용 스레드의 메시지 루프에서 돌고, 콜백은 상태 머신만 갱신한 뒤 동작을 넘긴다.
/// 콜백이 늦으면 Windows가 훅을 알리지 않고 제거하므로(Windows 7 이후), 주기적으로·절전 복귀 때 다시 등록한다.
/// </summary>
internal sealed class KeyboardHook : IHotkeySource
{
    private const uint WM_APP_SEND_MASK = Win32.WM_APP + 1;
    private const uint WM_APP_REINSTALL = Win32.WM_APP + 2;
    private const uint ReinstallIntervalMs = 30_000;

    private readonly HotkeyStateMachine _machine;
    private readonly Action<HotkeyAction, string?> _onAction;
    private readonly ManualResetEventSlim _ready = new();
    private Win32.LowLevelKeyboardProc? _proc; // GC가 대리자를 수거하지 않도록 필드로 보관
    private Thread? _thread;
    private uint _threadId;
    private IntPtr _hook;
    private Exception? _startError;
    private CaptureSession? _capture; // 단축키 입력 중일 때만 (Interlocked로 주고받음)

    private sealed record CaptureSession(HotkeyCapture Capture, Action<IReadOnlyList<int>> OnProgress, Action<IReadOnlyList<int>?> OnDone);

    /// <param name="onAction">훅 스레드에서 불린다. 빨리 반환해야 한다(UI 스레드로 넘기기만 할 것).</param>
    public KeyboardHook(HotkeyStateMachine machine, Action<HotkeyAction, string?> onAction)
    {
        _machine = machine;
        _onAction = onAction;
    }

    public void Start()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "carrij-keyboard-hook" };
        _thread.Start();
        _ready.Wait();
        if (_startError is not null) throw _startError;
    }

    /// <summary>
    /// 새 단축키 입력을 시작한다. 끝날 때까지 모든 키를 가로채고(시작 메뉴·앱 단축키가 동작하지 않음) Carrij 단축키도 멈춘다.
    /// 콜백은 훅 스레드에서 불리므로 UI 스레드로 넘기기만 해야 한다.
    /// </summary>
    /// <param name="onProgress">지금까지 누른 키.</param>
    /// <param name="onDone">모든 키를 떼면 누른 키, Esc나 <see cref="CancelCapture"/>로 취소되면 null.</param>
    public void BeginCapture(Action<IReadOnlyList<int>> onProgress, Action<IReadOnlyList<int>?> onDone)
    {
        var previous = Interlocked.Exchange(ref _capture, new CaptureSession(new HotkeyCapture(), onProgress, onDone));
        previous?.OnDone(null);
    }

    /// <summary>단축키 입력을 취소한다 (설정 창이 비활성화·닫힘·시간 초과).</summary>
    public void CancelCapture()
    {
        var session = Interlocked.Exchange(ref _capture, null);
        if (session is null) return;
        _machine.Reset();
        session.OnDone(null);
    }

    /// <summary>훅을 다시 등록한다 (절전 복귀·잠금 해제 때). 아무 스레드에서나 불러도 된다.</summary>
    public void Reinstall()
    {
        if (_threadId != 0) Win32.PostThreadMessage(_threadId, WM_APP_REINSTALL, IntPtr.Zero, IntPtr.Zero);
    }

    private void Run()
    {
        _threadId = Win32.GetCurrentThreadId();
        Win32.PeekMessage(out _, IntPtr.Zero, 0, 0, Win32.PM_NOREMOVE); // 메시지 큐 생성
        _proc = Callback;
        _hook = Install();
        if (_hook == IntPtr.Zero)
        {
            _startError = new Win32Exception(Marshal.GetLastWin32Error(), UiText.Current.KeyboardFailed);
            _ready.Set();
            return;
        }
        nuint timer = Win32.SetTimer(IntPtr.Zero, 0, ReinstallIntervalMs, IntPtr.Zero);
        _ready.Set();
        try
        {
            while (Win32.GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                switch (msg.message)
                {
                    case WM_APP_SEND_MASK:
                        if (!InputInjector.SendMenuMask()) Log.Warn("시작 메뉴 방지 키 주입 실패");
                        break;
                    case WM_APP_REINSTALL:
                        ReinstallNow(log: true);
                        break;
                    case Win32.WM_TIMER:
                        ReinstallNow(log: false);
                        break;
                }
            }
        }
        finally
        {
            if (timer != 0) Win32.KillTimer(IntPtr.Zero, timer);
            if (_hook != IntPtr.Zero) Win32.UnhookWindowsHookEx(_hook);
        }
    }

    private IntPtr Install() => Win32.SetWindowsHookEx(Win32.WH_KEYBOARD_LL, _proc!, Win32.GetModuleHandle(null), 0);

    /// <summary>Windows가 훅을 조용히 제거했어도 복구되도록 새로 건다. 이 스레드에서만 부른다.</summary>
    private void ReinstallNow(bool log)
    {
        IntPtr fresh = Install();
        if (fresh == IntPtr.Zero)
        {
            Log.Warn($"키보드 훅 재등록 실패 ({Marshal.GetLastWin32Error()})");
            return;
        }
        // 새 훅을 건 뒤 옛 훅을 뗀다 (사이에 놓치는 키가 없게). 같은 스레드라 콜백이 겹쳐 불리지 않는다.
        IntPtr old = _hook;
        _hook = fresh;
        if (old != IntPtr.Zero) Win32.UnhookWindowsHookEx(old);
        if (log) Log.Info("키보드 훅 재등록");
    }

    private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var kb = Marshal.PtrToStructure<Win32.KBDLLHOOKSTRUCT>(lParam);
            bool ours = (kb.flags & Win32.LLKHF_INJECTED) != 0 && kb.dwExtraInfo == InputInjector.Marker;
            if (!ours)
            {
                int message = (int)wParam;
                bool isDown = message is Win32.WM_KEYDOWN or Win32.WM_SYSKEYDOWN;
                if (Volatile.Read(ref _capture) is { } session)
                {
                    if (OnCaptureKey(session, (int)kb.vkCode, isDown)) return 1;
                    return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
                }
                KeyResult result;
                try
                {
                    result = _machine.OnKey((int)kb.vkCode, isDown, Environment.TickCount64);
                }
                catch (Exception ex)
                {
                    ThreadPool.QueueUserWorkItem(_ => Log.Error("단축키 처리 오류", ex));
                    result = default;
                }
                // 주입은 콜백 밖(메시지 루프)에서 한다
                if (result.InjectMask) Win32.PostThreadMessage(_threadId, WM_APP_SEND_MASK, IntPtr.Zero, IntPtr.Zero);
                if (result.Action != HotkeyAction.None) _onAction(result.Action, result.Reason);
                else if (result.Reason is { } diagnostic) ThreadPool.QueueUserWorkItem(_ => Log.Info(diagnostic)); // 디스크 쓰기는 콜백 밖에서
                if (result.Swallow) return 1;
            }
        }
        return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    /// <returns>키 이벤트를 가로챌지.</returns>
    private bool OnCaptureKey(CaptureSession session, int vk, bool isDown)
    {
        CaptureResult result;
        try
        {
            result = session.Capture.OnKey(vk, isDown);
        }
        catch (Exception ex)
        {
            ThreadPool.QueueUserWorkItem(_ => Log.Error("단축키 입력 오류", ex));
            CancelCapture();
            return false;
        }
        if (result.Step == CaptureStep.Progress)
        {
            if (result.Swallow) session.OnProgress([.. session.Capture.Combo]);
        }
        else if (Interlocked.CompareExchange(ref _capture, null, session) == session)
        {
            // 입력하는 동안 상태 머신은 키를 보지 못했으므로 눌린 키 목록을 비운다
            _machine.Reset();
            session.OnDone(result.Step == CaptureStep.Completed ? [.. session.Capture.Combo] : null);
        }
        return result.Swallow;
    }

    public static bool IsPhysicallyDown(int vk) => (Win32.GetAsyncKeyState(vk) & 0x8000) != 0;

    public void Dispose()
    {
        if (_threadId != 0) Win32.PostThreadMessage(_threadId, Win32.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _thread?.Join(TimeSpan.FromSeconds(1));
        _ready.Dispose();
    }
}
