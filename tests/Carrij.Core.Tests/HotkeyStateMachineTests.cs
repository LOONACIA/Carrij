using Carrij.Input;

namespace Carrij.Tests;

public class HotkeyStateMachineTests
{
    private const int LCtrl = 0xA2, RCtrl = 0xA3, LWin = 0x5B, RWin = 0x5C, LShift = 0xA0, Esc = 0x1B, D = 0x44, A = 0x41;

    private static HotkeyStateMachine Machine(Func<int, bool>? probe = null) =>
        new(Hotkey.Default, holdThresholdMs: 300, probe);

    [Fact]
    public void Hold_starts_on_combo_and_stops_on_release_after_threshold()
    {
        var m = Machine();
        Assert.Equal(HotkeyAction.None, m.OnKey(LCtrl, true, 0).Action);
        var start = m.OnKey(LWin, true, 10);
        Assert.Equal(HotkeyAction.Start, start.Action);
        Assert.True(start.InjectMask);
        Assert.False(start.Swallow);
        Assert.Equal(HotkeyPhase.Pressed, m.Phase);

        var stop = m.OnKey(LWin, false, 1500);
        Assert.Equal(HotkeyAction.Stop, stop.Action);
        Assert.Equal(HotkeyPhase.Busy, m.Phase);
        Assert.Equal(HotkeyAction.None, m.OnKey(LCtrl, false, 1510).Action);

        m.SetIdle();
        Assert.Equal(HotkeyPhase.Idle, m.Phase);
    }

    [Theory]
    [InlineData(LWin, LCtrl)]
    [InlineData(LCtrl, LWin)]
    [InlineData(RCtrl, RWin)]
    [InlineData(RWin, LCtrl)]
    public void Any_order_and_side_starts(int first, int second)
    {
        var m = Machine();
        m.OnKey(first, true, 0);
        Assert.Equal(HotkeyAction.Start, m.OnKey(second, true, 5).Action);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Short_tap_enters_toggle_and_next_tap_stops(bool releaseCtrlFirst)
    {
        var m = Machine();
        m.OnKey(LCtrl, true, 0);
        m.OnKey(LWin, true, 10);
        var release = releaseCtrlFirst ? LCtrl : LWin;
        var other = releaseCtrlFirst ? LWin : LCtrl;
        Assert.Equal(HotkeyAction.EnterToggle, m.OnKey(release, false, 120).Action);
        Assert.Equal(HotkeyPhase.Toggled, m.Phase);
        Assert.Equal(HotkeyAction.None, m.OnKey(other, false, 130).Action);

        // 탭 모드에서는 다른 키를 입력해도 취소되지 않는다
        Assert.Equal(HotkeyAction.None, m.OnKey(A, true, 500).Action);
        Assert.Equal(HotkeyAction.None, m.OnKey(A, false, 520).Action);
        Assert.Equal(HotkeyPhase.Toggled, m.Phase);

        m.OnKey(LCtrl, true, 3000);
        var stop = m.OnKey(LWin, true, 3010);
        Assert.Equal(HotkeyAction.Stop, stop.Action);
        Assert.True(stop.InjectMask);
        Assert.Equal(HotkeyPhase.Busy, m.Phase);
        // 멈춘 뒤 키를 떼도 아무 일 없음
        Assert.Equal(HotkeyAction.None, m.OnKey(LWin, false, 3100).Action);
        Assert.Equal(HotkeyAction.None, m.OnKey(LCtrl, false, 3110).Action);
    }

    [Fact]
    public void Other_key_while_held_cancels_and_passes_through()
    {
        var m = Machine();
        m.OnKey(LCtrl, true, 0);
        m.OnKey(LWin, true, 10);
        var r = m.OnKey(D, true, 50); // Ctrl+Win+D
        Assert.Equal(HotkeyAction.Cancel, r.Action);
        Assert.False(r.Swallow);
        Assert.Equal(HotkeyPhase.Idle, m.Phase);
        Assert.Equal(HotkeyAction.None, m.OnKey(D, false, 60).Action);
        Assert.Equal(HotkeyAction.None, m.OnKey(LWin, false, 70).Action);
        Assert.Equal(HotkeyAction.None, m.OnKey(LCtrl, false, 80).Action);
    }

    [Fact]
    public void Extra_modifier_held_is_a_different_shortcut()
    {
        var m = Machine();
        m.OnKey(LCtrl, true, 0);
        m.OnKey(LShift, true, 5);
        Assert.Equal(HotkeyAction.None, m.OnKey(LWin, true, 10).Action);
        Assert.Equal(HotkeyPhase.Idle, m.Phase);
    }

    [Fact]
    public void Hangul_key_without_key_up_does_not_block()
    {
        // 한/영(VK_HANGUL)·한자 키는 key up을 보내지 않을 수 있다
        var m = Machine(_ => true); // 실제 상태도 "눌림"으로 남는 최악의 경우
        m.OnKey(0x15, true, 0);
        m.OnKey(0x19, true, 10);
        m.OnKey(LCtrl, true, 1000);
        Assert.Equal(HotkeyAction.Start, m.OnKey(LWin, true, 1010).Action);
    }

    [Fact]
    public void Stuck_ordinary_key_does_not_block()
    {
        var m = Machine(_ => true); // key up을 놓친 일반 키
        m.OnKey(A, true, 0);
        m.OnKey(LCtrl, true, 1000);
        Assert.Equal(HotkeyAction.Start, m.OnKey(LWin, true, 1010).Action);
    }

    [Fact]
    public void Blocked_combo_reports_reason()
    {
        var m = Machine();
        m.OnKey(LShift, true, 0);
        m.OnKey(LCtrl, true, 5);
        var r = m.OnKey(LWin, true, 10);
        Assert.Equal(HotkeyAction.None, r.Action);
        Assert.Contains("0xA0", r.Reason);
    }

    [Fact]
    public void Auto_repeat_does_not_retrigger()
    {
        var m = Machine();
        m.OnKey(LCtrl, true, 0);
        Assert.Equal(HotkeyAction.Start, m.OnKey(LWin, true, 10).Action);
        for (int t = 500; t < 1000; t += 30)
        {
            Assert.Equal(HotkeyAction.None, m.OnKey(LWin, true, t).Action);
            Assert.Equal(HotkeyAction.None, m.OnKey(LCtrl, true, t + 1).Action);
        }
        Assert.Equal(HotkeyPhase.Pressed, m.Phase);
    }

    [Fact]
    public void Win_alone_or_ctrl_alone_does_nothing()
    {
        var m = Machine();
        Assert.Equal(HotkeyAction.None, m.OnKey(LWin, true, 0).Action);
        Assert.Equal(HotkeyAction.None, m.OnKey(LWin, false, 50).Action);
        Assert.Equal(HotkeyAction.None, m.OnKey(LCtrl, true, 100).Action);
        Assert.Equal(HotkeyAction.None, m.OnKey(LCtrl, false, 150).Action);
        Assert.Equal(HotkeyPhase.Idle, m.Phase);
    }

    [Fact]
    public void Esc_while_recording_is_swallowed_until_its_key_up()
    {
        var m = Machine();
        m.OnKey(LCtrl, true, 0);
        m.OnKey(LWin, true, 10);
        m.OnKey(LWin, false, 100);
        m.OnKey(LCtrl, false, 110); // 탭 모드

        var down = m.OnKey(Esc, true, 1000);
        Assert.True(down.Swallow);
        Assert.Equal(HotkeyAction.Cancel, down.Action);
        Assert.Equal(HotkeyPhase.Idle, m.Phase);
        Assert.True(m.OnKey(Esc, true, 1500).Swallow);  // 자동 반복
        Assert.True(m.OnKey(Esc, false, 1600).Swallow); // 짝이 되는 up

        // 대기 중의 Esc는 그대로 통과
        Assert.False(m.OnKey(Esc, true, 2000).Swallow);
        Assert.False(m.OnKey(Esc, false, 2050).Swallow);
    }

    [Fact]
    public void Esc_while_holding_combo_cancels()
    {
        var m = Machine();
        m.OnKey(LCtrl, true, 0);
        m.OnKey(LWin, true, 10);
        var r = m.OnKey(Esc, true, 400);
        Assert.True(r.Swallow);
        Assert.Equal(HotkeyAction.Cancel, r.Action);
        Assert.Equal(HotkeyAction.None, m.OnKey(LWin, false, 500).Action);
    }

    [Fact]
    public void Busy_reports_busy_and_ignores_esc()
    {
        var m = Machine();
        m.OnKey(LCtrl, true, 0);
        m.OnKey(LWin, true, 10);
        m.OnKey(LWin, false, 1000);
        m.OnKey(LCtrl, false, 1010);
        Assert.Equal(HotkeyPhase.Busy, m.Phase);

        m.OnKey(LCtrl, true, 2000);
        var busy = m.OnKey(LWin, true, 2010);
        Assert.Equal(HotkeyAction.Busy, busy.Action);
        Assert.True(busy.InjectMask);
        Assert.Equal(HotkeyPhase.Busy, m.Phase);
        Assert.False(m.OnKey(Esc, true, 2100).Swallow);
    }

    [Fact]
    public void Force_stop_and_cancel_only_apply_while_recording()
    {
        var m = Machine();
        Assert.False(m.ForceStop());
        Assert.False(m.CancelRecording());
        m.OnKey(LCtrl, true, 0);
        m.OnKey(LWin, true, 10);
        Assert.True(m.ForceStop());
        Assert.Equal(HotkeyPhase.Busy, m.Phase);
        // Busy에서 키를 떼도 두 번째 Stop은 없다
        Assert.Equal(HotkeyAction.None, m.OnKey(LWin, false, 400).Action);
        Assert.False(m.CancelRecording());
        m.SetIdle();
        Assert.True(m.TryEnterBusy());
        Assert.False(m.TryEnterBusy());
    }

    [Fact]
    public void Stale_key_is_pruned_using_physical_state()
    {
        var physical = new HashSet<int>();
        var m = Machine(vk => physical.Contains(vk));
        physical.Add(LCtrl);
        m.OnKey(LCtrl, true, 0);
        physical.Remove(LCtrl); // Ctrl up을 놓침 (보안 데스크톱 전환 등)

        physical.Add(LWin);
        Assert.Equal(HotkeyAction.None, m.OnKey(LWin, true, 1000).Action);
        Assert.Equal(HotkeyPhase.Idle, m.Phase);
    }

    [Fact]
    public void Reset_clears_keys_but_keeps_busy()
    {
        var m = Machine();
        m.OnKey(LCtrl, true, 0);
        m.Reset();
        Assert.Equal(HotkeyAction.None, m.OnKey(LWin, true, 10).Action);

        var busy = Machine();
        busy.OnKey(LCtrl, true, 0);
        busy.OnKey(LWin, true, 10);
        busy.ForceStop();
        busy.Reset();
        Assert.Equal(HotkeyPhase.Busy, busy.Phase);
    }

    [Fact]
    public void Single_function_key_hotkey_needs_no_mask()
    {
        var m = new HotkeyStateMachine(Hotkey.Parse(["F13"]), 300);
        var start = m.OnKey(0x7C, true, 0);
        Assert.Equal(HotkeyAction.Start, start.Action);
        Assert.False(start.InjectMask);
        Assert.Equal(HotkeyAction.Stop, m.OnKey(0x7C, false, 800).Action);
    }

    [Fact]
    public void Alt_combo_needs_mask()
    {
        Assert.True(Hotkey.Parse(["Ctrl", "Alt"]).NeedsMenuMask);
        Assert.False(Hotkey.Parse(["Ctrl", "Shift"]).NeedsMenuMask);
    }

    [Theory]
    [InlineData("Hyper")]
    [InlineData("F25")]
    [InlineData("0xZZ")]
    public void Unknown_key_names_are_rejected(string name)
    {
        Assert.Throws<FormatException>(() => Hotkey.Parse(["Ctrl", name]));
    }

    [Fact]
    public void Hex_virtual_key_is_accepted()
    {
        var hotkey = Hotkey.Parse(["0x7C"]);
        Assert.Equal([0x7C], hotkey.Groups[0]);
    }

    [Theory]
    [InlineData(false)] // 누른 채 녹음 중
    [InlineData(true)]  // 탭 모드로 녹음 중
    public void Reset_during_recording_keeps_it_stoppable(bool toggled)
    {
        // 녹음 중에 키 상태를 비워도(단축키 입력이 끝남 등) 녹음은 끝낼 수 있어야 한다: 다음 탭과 최대 길이 모두
        var m = Machine();
        m.OnKey(LCtrl, true, 0);
        m.OnKey(LWin, true, 10);
        if (toggled) { m.OnKey(LWin, false, 100); m.OnKey(LCtrl, false, 110); }
        m.Reset();
        Assert.Equal(HotkeyPhase.Toggled, m.Phase);
        m.OnKey(LCtrl, true, 5000);
        Assert.Equal(HotkeyAction.Stop, m.OnKey(LWin, true, 5010).Action);

        var m2 = Machine();
        m2.OnKey(LCtrl, true, 0);
        m2.OnKey(LWin, true, 10);
        m2.Reset();
        Assert.True(m2.ForceStop());
    }
}
