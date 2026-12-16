using System.Text.Json.Nodes;
using Voxt.Input;

namespace Voxt.Tests;

public class HotkeyCaptureTests
{
    private const int LCtrl = 0xA2, RCtrl = 0xA3, LWin = 0x5B, LAlt = 0xA4, LShift = 0xA0, Esc = 0x1B, Space = 0x20, F13 = 0x7C, Hangul = 0x15;

    [Fact]
    public void Combo_completes_when_all_keys_are_released_and_everything_is_swallowed()
    {
        var c = new HotkeyCapture();
        Assert.Equal(new CaptureResult(CaptureStep.Progress, true), c.OnKey(LCtrl, true));
        Assert.Equal(new CaptureResult(CaptureStep.Progress, true), c.OnKey(LWin, true));
        Assert.Equal(new CaptureResult(CaptureStep.Progress, true), c.OnKey(LWin, true)); // 자동 반복
        Assert.Equal(new CaptureResult(CaptureStep.Progress, true), c.OnKey(LCtrl, false));
        Assert.Equal(new CaptureResult(CaptureStep.Completed, true), c.OnKey(LWin, false));
        Assert.Equal([LCtrl, LWin], c.Combo);
    }

    [Fact]
    public void Esc_first_cancels_but_esc_inside_a_combo_is_recorded()
    {
        Assert.Equal(CaptureStep.Cancelled, new HotkeyCapture().OnKey(Esc, true).Step);

        var c = new HotkeyCapture();
        c.OnKey(LCtrl, true);
        Assert.Equal(CaptureStep.Progress, c.OnKey(Esc, true).Step);
        Assert.Contains(Esc, c.Combo);
    }

    [Fact]
    public void Key_up_from_before_capture_passes_through()
    {
        var c = new HotkeyCapture();
        Assert.Equal(new CaptureResult(CaptureStep.Progress, false), c.OnKey(Space, false)); // 버튼을 Space로 누른 경우
        Assert.Empty(c.Combo);
    }

    [Fact]
    public void Ime_keys_are_ignored()
    {
        var c = new HotkeyCapture();
        Assert.False(c.OnKey(Hangul, true).Swallow);
        c.OnKey(F13, true);
        Assert.Equal(CaptureStep.Completed, c.OnKey(F13, false).Step);
        Assert.Equal([F13], c.Combo);
    }

    [Theory]
    [InlineData(new[] { RCtrl, LWin }, "Ctrl,Win")]
    [InlineData(new[] { LWin, LCtrl }, "Ctrl,Win")]          // 누른 순서와 관계없이 같은 순서
    [InlineData(new[] { LShift, LAlt, LCtrl }, "Ctrl,Alt,Shift")]
    [InlineData(new[] { LCtrl, F13 }, "Ctrl,F13")]
    [InlineData(new[] { LCtrl, Space }, "Ctrl,0x20")]
    public void Names_for_virtual_keys(int[] vks, string expected)
    {
        Assert.Equal(expected, string.Join(",", Hotkey.NamesFor(vks)));
    }

    [Theory]
    [InlineData("Ctrl,Win", true)]
    [InlineData("Ctrl,Alt", true)]
    [InlineData("Ctrl,Win,Shift", true)]
    [InlineData("F13", true)]
    [InlineData("Ctrl,F24", true)]
    [InlineData("Ctrl", false)]         // 수정키 하나
    [InlineData("Ctrl,0x20", false)]    // Space는 앱에도 입력됨
    [InlineData("Ctrl,F5", false)]      // 앱 단축키와 겹침
    [InlineData("F13,F14", false)]
    [InlineData("Alt,Shift", false)]    // 입력 언어 전환
    public void Settings_validation(string names, bool ok)
    {
        var error = Hotkey.ValidateForSettings(names.Split(','));
        Assert.Equal(ok, error is null);
        if (ok) Hotkey.Parse(names.Split(',')); // 통과한 조합은 해석도 된다
    }
}

public class HotkeyChangeTests
{
    private const int LCtrl = 0xA2, LWin = 0x5B, LAlt = 0xA4;

    [Fact]
    public void New_hotkey_applies_and_old_one_stops_working()
    {
        var m = new HotkeyStateMachine(Hotkey.Default, 300);
        Assert.True(m.SetHotkey(Hotkey.Parse(["Ctrl", "Alt"])));
        m.OnKey(LCtrl, true, 0);
        Assert.Equal(HotkeyAction.None, m.OnKey(LWin, true, 10).Action);
        m.OnKey(LWin, false, 20);
        Assert.Equal(HotkeyAction.Start, m.OnKey(LAlt, true, 30).Action);
    }

    [Fact]
    public void Hotkey_cannot_change_while_recording_but_can_while_busy()
    {
        var m = new HotkeyStateMachine(Hotkey.Default, 300);
        m.OnKey(LCtrl, true, 0);
        m.OnKey(LWin, true, 10);
        Assert.False(m.SetHotkey(Hotkey.Parse(["Ctrl", "Alt"])));
        m.ForceStop();
        Assert.True(m.SetHotkey(Hotkey.Parse(["Ctrl", "Alt"])));
    }

    [Fact]
    public void Hold_threshold_change_applies_to_next_press()
    {
        var m = new HotkeyStateMachine(Hotkey.Default, 300) { HoldThresholdMs = 600 };
        m.OnKey(LCtrl, true, 0);
        m.OnKey(LWin, true, 0);
        Assert.Equal(HotkeyAction.EnterToggle, m.OnKey(LWin, false, 500).Action); // 300이었으면 홀드
    }
}

public class SettingsServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "voxt-tests-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "settings.json");

    [Fact]
    public void Set_applies_saves_and_notifies()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{\n  // 메모\n  \"hotkey\": [\"Ctrl\", \"Win\"],\n  \"paste\": { \"restoreDelayMs\": 500 }\n}");
        var service = new SettingsService(SettingsStore.Load(FilePath, out _), FilePath, TimeSpan.Zero);
        int changed = 0;
        service.Changed += () => changed++;

        service.Set(["paste", "restoreDelayMs"], 900, s => s.Paste.RestoreDelayMs = 900);
        service.Set(["hotkey"], new JsonArray("Ctrl", "Alt"), s => s.Hotkey = ["Ctrl", "Alt"]);
        service.Set(["microphone"], new JsonObject { ["id"] = "{0.0.1}.{abc}", ["name"] = "USB 마이크" },
            s => s.Microphone = new MicrophoneSettings { Id = "{0.0.1}.{abc}", Name = "USB 마이크" });

        Assert.Equal(3, changed);
        Assert.Equal(900, service.Current.Paste.RestoreDelayMs);
        var reloaded = SettingsStore.Load(FilePath, out var error);
        Assert.Null(error);
        Assert.Equal(900, reloaded.Paste.RestoreDelayMs);
        Assert.Equal(["Ctrl", "Alt"], reloaded.Hotkey);
        Assert.Equal("USB 마이크", reloaded.Microphone.Name);
        Assert.Contains("// 메모", File.ReadAllText(FilePath));
    }

    [Fact]
    public void Old_file_without_microphone_loads_default_device()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, """{ "microphone": null, "hotkey": null }""");
        var settings = SettingsStore.Load(FilePath, out var error);
        Assert.Null(error);
        Assert.NotNull(settings.Microphone);
        Assert.Null(settings.Microphone.Id);
        Assert.Equal(["Ctrl", "Win"], settings.Hotkey);
    }

    [Fact]
    public void Save_failure_is_reported_and_value_still_applies()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ broken");
        var service = new SettingsService(new AppSettings(), FilePath, TimeSpan.Zero);
        string? failure = null;
        service.SaveFailed += e => failure = e;
        service.Set(["language"], "en", s => s.Language = "en");
        Assert.NotNull(failure);
        Assert.Equal("en", service.Current.Language);
        Assert.Equal("{ broken", File.ReadAllText(FilePath));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }
}
