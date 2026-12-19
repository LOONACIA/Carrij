using System.Text.Json.Nodes;
using Microsoft.Extensions.Time.Testing;

namespace Carrij.Tests;

public class SettingsServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "carrij-tests-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "settings.json");

    [Fact]
    public void Set_applies_and_saves_keeping_comments()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{\n  // 메모\n  \"hotkey\": [\"Ctrl\", \"Win\"],\n  \"paste\": { \"restoreDelayMs\": 500 }\n}");
        var service = new SettingsService(SettingsStore.Load(FilePath, out _), FilePath, TimeSpan.Zero);
        service.Set(["paste", "restoreDelayMs"], 900, s => s.Paste.RestoreDelayMs = 900);
        service.Set(["hotkey"], new JsonArray("Ctrl", "Alt"), s => s.Hotkey = ["Ctrl", "Alt"]);
        service.Set(["microphone"], new JsonObject { ["id"] = "{0.0.1}.{abc}", ["name"] = "USB 마이크" },
            s => s.Microphone = new MicrophoneSettings { Id = "{0.0.1}.{abc}", Name = "USB 마이크" });

        Assert.Equal(900, service.Current.Paste.RestoreDelayMs);
        var reloaded = SettingsStore.Load(FilePath, out var error);
        Assert.Null(error);
        Assert.Equal(900, reloaded.Paste.RestoreDelayMs);
        Assert.Equal(["Ctrl", "Alt"], reloaded.Hotkey);
        Assert.Equal("USB 마이크", reloaded.Microphone.Name);
        Assert.Contains("// 메모", File.ReadAllText(FilePath));
    }

    [Fact]
    public void Log_never_contains_a_device_token_even_inside_a_saved_object()
    {
        var remembered = new JsonObject { ["url"] = "http://192.0.2.10:8765", ["token"] = "secret-tok", ["servers"] = new JsonArray(new JsonObject { ["token"] = "secret-2" }) };
        Assert.DoesNotContain("secret", SettingsService.ForLog("remembered", remembered));
        Assert.DoesNotContain("secret", SettingsService.ForLog("token", JsonValue.Create("secret-tok")));
        Assert.Contains("192.0.2.10", SettingsService.ForLog("remembered", remembered));
        Assert.Equal("secret-tok", remembered["token"]!.GetValue<string>()); // 저장할 값은 건드리지 않는다
    }

    [Fact]
    public void Switching_to_this_pc_keeps_the_remote_token_on_disk_until_it_is_restored()
    {
        Directory.CreateDirectory(_dir);
        var service = new SettingsService(new AppSettings(), FilePath, TimeSpan.Zero);
        Carrij.Client.ServerConnection.Connect(service, "http://192.0.2.10:8765", "tok-1", "srv-1", "맥", "dev-1");
        Carrij.Client.ServerConnection.Connect(service, null, null, null, null); // 이 PC로

        var onDisk = SettingsStore.Load(FilePath, out _).Server;
        Assert.Null(onDisk.Url);
        Assert.Null(onDisk.Token);
        Assert.Equal(("http://192.0.2.10:8765", "tok-1", "srv-1"), (onDisk.Remembered?.Url, onDisk.Remembered?.Token, onDisk.Remembered?.Id));

        // 다시 이 PC로 가도(원격이 아니므로) 기억은 그대로
        Carrij.Client.ServerConnection.Connect(service, null, null, null, null);
        Assert.Equal("tok-1", SettingsStore.Load(FilePath, out _).Server.Remembered?.Token);

        Assert.True(Carrij.Client.ServerConnection.RestoreRemembered(service));
        onDisk = SettingsStore.Load(FilePath, out _).Server;
        Assert.Equal(("http://192.0.2.10:8765", "tok-1", "srv-1", "dev-1"), (onDisk.Url, onDisk.Token, onDisk.Id, onDisk.DeviceId));
        Assert.Null(onDisk.Remembered);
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

    private sealed class InlineDispatcher : IUiDispatcher
    {
        public bool CheckAccess() => true;
        public void Post(Action action) => action();
    }

    [Fact]
    public void Save_waits_for_last_change_unless_flushed()
    {
        var time = new FakeTimeProvider();
        using var service = new SettingsService(new AppSettings(), FilePath, TimeSpan.FromSeconds(1),
            new InlineDispatcher(), time);

        service.Set(["language"], "en", s => s.Language = "en");
        time.Advance(TimeSpan.FromMilliseconds(500));
        Assert.False(File.Exists(FilePath));
        service.Set(["paste", "restoreDelayMs"], 900, s => s.Paste.RestoreDelayMs = 900);
        time.Advance(TimeSpan.FromMilliseconds(999));
        Assert.False(File.Exists(FilePath));

        time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.True(File.Exists(FilePath));
        var saved = SettingsStore.Load(FilePath, out var error);
        Assert.Null(error);
        Assert.Equal("en", saved.Language);
        Assert.Equal(900, saved.Paste.RestoreDelayMs);

        service.Set(["language"], "ko", s => s.Language = "ko");
        service.Flush();
        Assert.Equal("ko", SettingsStore.Load(FilePath, out error).Language);
        Assert.Null(error);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }
}
