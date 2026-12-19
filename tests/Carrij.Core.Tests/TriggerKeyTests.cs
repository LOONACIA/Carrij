using Carrij.Input;

namespace Carrij.Tests;

/// <summary>보조키 + 일반 키(트리거 키) 단축키. 예: Alt+Caps Lock.</summary>
public class TriggerKeyTests
{
    private const int LAlt = 0xA4, RAlt = 0xA5, LCtrl = 0xA2, Caps = 0x14, A = 0x41;

    private static HotkeyStateMachine AltCaps() => new(Hotkey.Parse(["Alt", "CapsLock"]), holdThresholdMs: 300);

    [Fact]
    public void Parse_names_trigger_key_and_display()
    {
        var hotkey = Hotkey.Parse(["Alt", "capslock"]); // 대소문자 무관
        Assert.Equal([0x14], hotkey.Groups[1]);
        Assert.Equal([Caps], hotkey.TriggerKeys);
        Assert.Equal("Alt+Caps Lock", hotkey.Display);
        Assert.True(hotkey.NeedsMenuMask); // Alt를 혼자 뗀 것처럼 보이면 메뉴 막대가 열린다
        Assert.Empty(Hotkey.Default.TriggerKeys);
        Assert.Equal([0x41], Hotkey.Parse(["Ctrl", "a"]).Groups[1]);
        Assert.Equal("Caps Lock", Hotkey.DisplayName("0x14"));
        Assert.Equal("Space", Hotkey.DisplayName("space"));
    }

    [Fact]
    public void Hold_swallows_trigger_down_repeat_and_up_but_not_modifier()
    {
        var m = AltCaps();
        Assert.False(m.OnKey(LAlt, true, 0).Swallow);

        var start = m.OnKey(Caps, true, 10);
        Assert.Equal(HotkeyAction.Start, start.Action);
        Assert.True(start.Swallow);      // Caps Lock 켜짐 상태가 바뀌지 않게
        Assert.True(start.InjectMask);

        var repeat = m.OnKey(Caps, true, 600);
        Assert.Equal(HotkeyAction.None, repeat.Action);
        Assert.True(repeat.Swallow);

        var stop = m.OnKey(Caps, false, 1500);
        Assert.Equal(HotkeyAction.Stop, stop.Action);
        Assert.True(stop.Swallow);
        Assert.False(m.OnKey(LAlt, false, 1510).Swallow);
    }

    [Fact]
    public void Tap_toggles_and_second_tap_stops_with_trigger_swallowed()
    {
        var m = AltCaps();
        m.OnKey(LAlt, true, 0);
        m.OnKey(Caps, true, 10);
        var toggle = m.OnKey(Caps, false, 100);
        Assert.Equal(HotkeyAction.EnterToggle, toggle.Action);
        Assert.True(toggle.Swallow);
        m.OnKey(LAlt, false, 110);

        // 탭 모드에서 그냥 Caps Lock은 평소대로
        Assert.False(m.OnKey(Caps, true, 500).Swallow);
        Assert.False(m.OnKey(Caps, false, 520).Swallow);
        Assert.Equal(HotkeyPhase.Toggled, m.Phase);

        m.OnKey(RAlt, true, 3000); // 오른쪽 Alt도 같은 그룹
        var stop = m.OnKey(Caps, true, 3010);
        Assert.Equal(HotkeyAction.Stop, stop.Action);
        Assert.True(stop.Swallow);
        Assert.True(m.OnKey(Caps, false, 3100).Swallow);
        Assert.False(m.OnKey(RAlt, false, 3110).Swallow);
    }

    [Fact]
    public void Trigger_pressed_before_modifier_is_not_a_hotkey()
    {
        var m = AltCaps();
        Assert.False(m.OnKey(Caps, true, 0).Swallow); // 이미 앱에 전달됨
        var alt = m.OnKey(LAlt, true, 10);
        Assert.Equal(HotkeyAction.None, alt.Action);
        Assert.Equal(HotkeyPhase.Idle, m.Phase);
        Assert.False(m.OnKey(Caps, false, 20).Swallow);
    }

    [Fact]
    public void Trigger_alone_or_with_extra_modifier_passes_through()
    {
        var m = AltCaps();
        Assert.False(m.OnKey(Caps, true, 0).Swallow);
        Assert.False(m.OnKey(Caps, false, 10).Swallow);

        m.OnKey(LCtrl, true, 100);
        m.OnKey(LAlt, true, 110);
        var extra = m.OnKey(Caps, true, 120); // Ctrl+Alt+Caps Lock은 다른 단축키
        Assert.Equal(HotkeyAction.None, extra.Action);
        Assert.False(extra.Swallow);
        Assert.Equal(HotkeyPhase.Idle, m.Phase);
    }

    [Fact]
    public void Releasing_modifier_first_stops_and_trigger_up_is_still_swallowed()
    {
        var m = AltCaps();
        m.OnKey(LAlt, true, 0);
        m.OnKey(Caps, true, 10);
        var stop = m.OnKey(LAlt, false, 1000);
        Assert.Equal(HotkeyAction.Stop, stop.Action);
        Assert.False(stop.Swallow); // Alt는 통과 (메뉴 막대는 시작할 때 주입한 키로 막음)
        Assert.True(m.OnKey(Caps, true, 1100).Swallow);  // 자동 반복
        Assert.True(m.OnKey(Caps, false, 1200).Swallow);
    }

    [Fact]
    public void Other_key_while_held_cancels_but_trigger_up_stays_swallowed()
    {
        var m = AltCaps();
        m.OnKey(LAlt, true, 0);
        m.OnKey(Caps, true, 10);
        var other = m.OnKey(A, true, 50);
        Assert.Equal(HotkeyAction.Cancel, other.Action);
        Assert.False(other.Swallow);
        Assert.True(m.OnKey(Caps, false, 60).Swallow); // down을 가로챘으니 up도
    }

    [Fact]
    public void Busy_combo_is_swallowed_too()
    {
        var m = AltCaps();
        m.OnKey(LAlt, true, 0);
        m.OnKey(Caps, true, 10);
        m.OnKey(Caps, false, 1000); // Stop → Busy
        var busy = m.OnKey(Caps, true, 1100);
        Assert.Equal(HotkeyAction.Busy, busy.Action);
        Assert.True(busy.Swallow);
        Assert.True(m.OnKey(Caps, false, 1200).Swallow);
    }

    [Fact]
    public void Reset_forgets_swallowed_keys()
    {
        var m = AltCaps();
        m.OnKey(LAlt, true, 0);
        m.OnKey(Caps, true, 10);
        m.Reset(); // 절전·잠금 해제: 놓친 up 때문에 계속 가로채는 일이 없게
        Assert.False(m.OnKey(Caps, true, 2000).Swallow);
    }

    [Fact]
    public void Modifier_only_hotkey_never_swallows()
    {
        var m = new HotkeyStateMachine(Hotkey.Default, 300);
        m.OnKey(LCtrl, true, 0);
        var start = m.OnKey(0x5B, true, 10);
        Assert.Equal(HotkeyAction.Start, start.Action);
        Assert.False(start.Swallow);
        Assert.False(m.OnKey(0x5B, false, 1000).Swallow);
    }
}
