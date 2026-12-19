namespace Carrij.Input;

public enum HotkeyAction
{
    None,
    /// <summary>단축키가 눌려 녹음을 시작한다 (홀드인지 탭인지는 아직 모름).</summary>
    Start,
    /// <summary>짧게 눌렀다 떼서 탭 모드로 녹음을 계속한다.</summary>
    EnterToggle,
    /// <summary>녹음을 끝내고 변환한다.</summary>
    Stop,
    /// <summary>녹음을 취소한다.</summary>
    Cancel,
    /// <summary>변환 중에 단축키를 눌렀다.</summary>
    Busy,
}

public enum HotkeyPhase
{
    Idle,
    /// <summary>단축키를 누른 채 녹음 중.</summary>
    Pressed,
    /// <summary>탭으로 시작해 키를 뗀 채 녹음 중.</summary>
    Toggled,
    /// <summary>변환 중. 끝나면 외부에서 <see cref="HotkeyStateMachine.SetIdle"/>를 부른다.</summary>
    Busy,
}

/// <param name="Swallow">true면 이 키 이벤트를 다른 앱에 넘기지 않는다.</param>
/// <param name="InjectMask">true면 Win/Alt를 뗄 때 시작 메뉴·메뉴 막대가 열리지 않도록 더미 키를 주입한다.</param>
public readonly record struct KeyResult(bool Swallow, HotkeyAction Action, bool InjectMask = false, string? Reason = null);

/// <summary>
/// 단축키(기본 Ctrl+Win) 홀드·탭 판정. 키보드 훅 스레드에서 불리므로 빠르고 스레드에 안전해야 한다.
/// 보조키는 가로채지 않고 통과시킨다. 가로채는 것은 두 가지:
/// - 녹음 중의 Esc: down부터 짝이 되는 up까지
/// - 조합의 트리거 키(Alt+Caps Lock의 Caps Lock 등 보조키가 아닌 키): 조합을 이룬 down부터 자동 반복, 짝이 되는 up까지.
///   그래야 대소문자가 바뀌거나 앱에 글자가 입력되지 않는다. 트리거 키는 보조키를 누른 뒤 마지막에 눌러야 조합이 된다
///   (먼저 누르면 그 키가 이미 앱에 전달됐으므로 평소 동작으로 둔다)
/// </summary>
public sealed class HotkeyStateMachine
{
    public const int VK_ESCAPE = 0x1B;

    /// <summary>
    /// 추적하지 않는 키. 한국어 키보드의 한/영·한자 키처럼 key up을 보내지 않는 입력기 키가 있어서,
    /// 추적하면 "계속 눌린 키"로 남아 단축키를 막는다. (VK_HANGUL, VK_IME_ON, VK_JUNJA, VK_FINAL, VK_HANJA,
    /// VK_IME_OFF, VK_CONVERT, VK_NONCONVERT, VK_PROCESSKEY, VK_PACKET, 0xFF)
    /// </summary>
    private static readonly HashSet<int> Untracked = [0x15, 0x16, 0x17, 0x18, 0x19, 0x1A, 0x1C, 0x1D, 0xE5, 0xE7, 0xFF];

    /// <summary>함께 눌려 있으면 "다른 단축키"로 보는 보조키 (Shift, Ctrl, Alt, Win).</summary>
    private static readonly HashSet<int> ModifierKeys = [0x10, 0x11, 0x12, 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C];

    private int[][] _groups;
    private HashSet<int> _comboKeys;
    private IReadOnlySet<int> _triggers;
    private bool _needsMask;
    private int _holdThresholdMs;
    private readonly Func<int, bool>? _isPhysicallyDown;
    private readonly HashSet<int> _down = [];
    /// <summary>down을 가로챈 트리거 키. 자동 반복과 up까지 가로챈다.</summary>
    private readonly HashSet<int> _swallowed = [];
    private readonly Lock _gate = new();
    private HotkeyPhase _phase = HotkeyPhase.Idle;
    private long _pressedAt;
    private bool _swallowingEsc;

    /// <param name="isPhysicallyDown">
    /// 놓친 key up(잠금 화면 전환 등) 때문에 눌린 키 목록이 틀어지지 않도록, 새 키가 눌릴 때 나머지 키를 실제 상태로 다시 확인한다.
    /// </param>
    public HotkeyStateMachine(Hotkey hotkey, int holdThresholdMs, Func<int, bool>? isPhysicallyDown = null)
    {
        _groups = hotkey.Groups;
        _comboKeys = [.. _groups.SelectMany(g => g)];
        _triggers = hotkey.TriggerKeys;
        _needsMask = hotkey.NeedsMenuMask;
        _holdThresholdMs = holdThresholdMs;
        _isPhysicallyDown = isPhysicallyDown;
    }

    public HotkeyPhase Phase
    {
        get { lock (_gate) return _phase; }
    }

    /// <summary>이보다 짧게 눌렀다 떼면 탭 모드.</summary>
    public int HoldThresholdMs
    {
        get { lock (_gate) return _holdThresholdMs; }
        set { lock (_gate) _holdThresholdMs = value; }
    }

    /// <summary>단축키를 바꾼다. 녹음 중이면 바꾸지 않고 false (끝내는 조합이 바뀌면 안 되므로).</summary>
    public bool SetHotkey(Hotkey hotkey)
    {
        lock (_gate)
        {
            if (_phase is HotkeyPhase.Pressed or HotkeyPhase.Toggled) return false;
            _groups = hotkey.Groups;
            _comboKeys = [.. _groups.SelectMany(g => g)];
            _triggers = hotkey.TriggerKeys;
            _needsMask = hotkey.NeedsMenuMask;
            return true;
        }
    }

    public KeyResult OnKey(int vk, bool isDown, long nowMs)
    {
        if (Untracked.Contains(vk)) return default;
        lock (_gate)
        {
            // 이미 down을 가로챈 트리거 키는 자동 반복과 up도 가로챈다 (상태 판정은 그대로 한다)
            bool swallowed = _swallowed.Contains(vk);
            if (swallowed && !isDown) _swallowed.Remove(vk);
            var result = OnKeyLocked(vk, isDown, nowMs);
            return swallowed && !result.Swallow ? result with { Swallow = true } : result;
        }
    }

    private KeyResult OnKeyLocked(int vk, bool isDown, long nowMs)
    {
        bool repeat = isDown && _down.Contains(vk);
        if (isDown)
        {
            if (!repeat) PruneStale(vk);
            _down.Add(vk);
        }
        else
        {
            _down.Remove(vk);
        }

        if (vk == VK_ESCAPE) return OnEscape(isDown);

        bool fresh = isDown && !repeat;
        switch (_phase)
        {
            case HotkeyPhase.Idle:
                if (fresh && ComboJustFormed(vk))
                {
                    _phase = HotkeyPhase.Pressed;
                    _pressedAt = nowMs;
                    return new KeyResult(SwallowTrigger(vk), HotkeyAction.Start, _needsMask);
                }
                if (fresh && BlockedBy(vk) is { } blocker)
                    return new KeyResult(false, HotkeyAction.None, Reason: $"단축키 무시: 다른 보조키가 눌려 있음 ({blocker})");
                break;

            case HotkeyPhase.Pressed:
                if (fresh && !_comboKeys.Contains(vk))
                {
                    // Ctrl+Win+D 같은 Windows 단축키: 녹음만 취소하고 키는 그대로 통과
                    _phase = HotkeyPhase.Idle;
                    return new KeyResult(false, HotkeyAction.Cancel, Reason: UiText.Current.OtherKey);
                }
                if (!isDown && _comboKeys.Contains(vk) && !ComboHeld())
                {
                    if (nowMs - _pressedAt < _holdThresholdMs)
                    {
                        _phase = HotkeyPhase.Toggled;
                        return new KeyResult(false, HotkeyAction.EnterToggle);
                    }
                    _phase = HotkeyPhase.Busy;
                    return new KeyResult(false, HotkeyAction.Stop);
                }
                break;

            case HotkeyPhase.Toggled:
                if (fresh && ComboJustFormed(vk))
                {
                    _phase = HotkeyPhase.Busy;
                    return new KeyResult(SwallowTrigger(vk), HotkeyAction.Stop, _needsMask);
                }
                break;

            case HotkeyPhase.Busy:
                if (fresh && ComboJustFormed(vk))
                    return new KeyResult(SwallowTrigger(vk), HotkeyAction.Busy, _needsMask);
                break;
        }
        return default;
    }

    private KeyResult OnEscape(bool isDown)
    {
        if (isDown)
        {
            if (_phase is HotkeyPhase.Pressed or HotkeyPhase.Toggled)
            {
                _phase = HotkeyPhase.Idle;
                _swallowingEsc = true;
                return new KeyResult(true, HotkeyAction.Cancel, Reason: UiText.Current.EscCancel);
            }
            // 소비한 Esc의 자동 반복
            if (_swallowingEsc) return new KeyResult(true, HotkeyAction.None);
            return default;
        }
        if (_swallowingEsc)
        {
            _swallowingEsc = false;
            return new KeyResult(true, HotkeyAction.None);
        }
        return default;
    }

    /// <summary>변환이 끝났거나 녹음을 버렸을 때. Busy일 때만 Idle로 돌아간다.</summary>
    public void SetIdle()
    {
        lock (_gate)
        {
            if (_phase == HotkeyPhase.Busy) _phase = HotkeyPhase.Idle;
        }
    }

    /// <summary>녹음 시작 실패, 마이크 분리, 절전 등. 녹음 중일 때만 Idle로 돌아간다.</summary>
    public bool CancelRecording()
    {
        lock (_gate)
        {
            if (_phase is not (HotkeyPhase.Pressed or HotkeyPhase.Toggled)) return false;
            _phase = HotkeyPhase.Idle;
            return true;
        }
    }

    /// <summary>최대 녹음 길이에 도달했을 때. 녹음 중이었으면 Busy로 바꾸고 true.</summary>
    public bool ForceStop()
    {
        lock (_gate)
        {
            if (_phase is not (HotkeyPhase.Pressed or HotkeyPhase.Toggled)) return false;
            _phase = HotkeyPhase.Busy;
            return true;
        }
    }

    /// <summary>단축키 없이 변환을 시작할 때(마지막 녹음 다시 변환). Idle이었으면 Busy로 바꾸고 true.</summary>
    public bool TryEnterBusy()
    {
        lock (_gate)
        {
            if (_phase != HotkeyPhase.Idle) return false;
            _phase = HotkeyPhase.Busy;
            return true;
        }
    }

    /// <summary>
    /// 눌린 키 목록을 비운다 (절전 복귀·잠금 해제, 단축키 입력이 끝났을 때). 변환 중이면 Busy는 유지한다.
    /// 녹음 중이면 녹음을 잃지 않게 탭 모드로 둔다: 떼는 것을 못 봤으므로 다음 탭이나 최대 길이로 끝난다
    /// (Idle로 돌리면 녹음은 계속되는데 끝낼 방법이 없어진다).
    /// </summary>
    public void Reset()
    {
        lock (_gate)
        {
            _down.Clear();
            _swallowed.Clear();
            _swallowingEsc = false;
            _phase = _phase switch
            {
                HotkeyPhase.Busy => HotkeyPhase.Busy,
                HotkeyPhase.Pressed or HotkeyPhase.Toggled => HotkeyPhase.Toggled,
                _ => HotkeyPhase.Idle,
            };
        }
    }

    private bool ComboHeld()
    {
        foreach (var group in _groups)
        {
            bool any = false;
            foreach (var key in group)
            {
                if (_down.Contains(key)) { any = true; break; }
            }
            if (!any) return false;
        }
        return true;
    }

    /// <summary>
    /// vk를 눌러 조합이 막 성립했는지. 트리거 키가 있는 조합은 트리거 키를 누를 때만 성립한다
    /// (트리거 키를 먼저 누르고 보조키를 나중에 누르면, 트리거 키는 이미 앱에 전달됐으므로 단축키로 보지 않는다).
    /// </summary>
    private bool ComboJustFormed(int vk) =>
        _comboKeys.Contains(vk) && (_triggers.Count == 0 || _triggers.Contains(vk)) && ComboHeld() && OtherModifiers().Count == 0;

    /// <summary>조합을 이룬 키가 트리거 키면 가로채기 시작한다.</summary>
    private bool SwallowTrigger(int vk)
    {
        if (!_triggers.Contains(vk)) return false;
        _swallowed.Add(vk);
        return true;
    }

    /// <summary>조합은 성립했지만 다른 보조키 때문에 무시될 때 그 키들 (진단 로그용).</summary>
    private string? BlockedBy(int vk)
    {
        if (!_comboKeys.Contains(vk) || !ComboHeld()) return null;
        var others = OtherModifiers();
        return others.Count == 0 ? null : string.Join(",", others.Select(k => $"0x{k:X2}"));
    }

    /// <summary>
    /// Ctrl+Shift+Win처럼 조합 밖의 보조키가 함께 눌려 있으면 다른 단축키로 본다.
    /// 일반 키는 보지 않는다 (key up을 놓친 키가 단축키를 영원히 막지 않도록).
    /// </summary>
    private List<int> OtherModifiers()
    {
        var others = new List<int>();
        foreach (var key in _down)
        {
            if (!_comboKeys.Contains(key) && ModifierKeys.Contains(key)) others.Add(key);
        }
        return others;
    }

    private void PruneStale(int currentVk)
    {
        if (_isPhysicallyDown is null || _down.Count == 0) return;
        // 가로챈 키는 Windows의 키 상태에 반영되지 않을 수 있으므로 실제 상태로 확인하지 않는다
        _down.RemoveWhere(k => k != currentVk && !_swallowed.Contains(k) && !_isPhysicallyDown(k));
    }
}
