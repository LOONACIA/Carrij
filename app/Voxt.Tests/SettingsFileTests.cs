using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace Voxt.Tests;

public class JsonValuePatcherTests
{
    private const string Commented = """
        {
          // 데스크톱
          "language": "auto", /* 짧은 녹음은 ko */
          "server": {
            "model": "2.0",   // GPU
            "device": "auto",
            "extra": { "model": "keep" },
          },
          "list": [ { "model": "keep" } ],
          "transcriptMode": "clean"
        }
        """;

    [Fact]
    public void Replaces_value_in_place_keeping_comments_and_layout()
    {
        var result = JsonValuePatcher.SetValue(Commented, ["server", "model"], JsonValue.Create("nano"));
        Assert.Equal(Commented.Replace("\"model\": \"2.0\",", "\"model\": \"nano\","), result);
    }

    [Fact]
    public void Only_the_exact_path_matches()
    {
        var result = JsonValuePatcher.SetValue(Commented, ["language"], JsonValue.Create("ko"));
        Assert.Contains("\"language\": \"ko\", /* 짧은 녹음은 ko */", result);
        Assert.Contains("\"extra\": { \"model\": \"keep\" }", result);
        Assert.Contains("[ { \"model\": \"keep\" } ]", result);
    }

    [Fact]
    public void Missing_property_is_added()
    {
        var result = JsonValuePatcher.SetValue("""{ "hotkey": ["Ctrl", "Win"] }""", ["server", "model"], JsonValue.Create("nano"));
        Assert.Equal("""{ "server": {"model":"nano"}, "hotkey": ["Ctrl", "Win"] }""", result);
    }

    [Fact]
    public void Missing_property_is_inserted_on_its_own_line_keeping_comments()
    {
        const string json = "{\r\n  // 노트북\r\n  \"server\": {\r\n    \"device\": \"cpu\" // CPU만\r\n  }\r\n}";
        var result = JsonValuePatcher.SetValue(json, ["server", "model"], JsonValue.Create("nano"));
        Assert.Equal("{\r\n  // 노트북\r\n  \"server\": {\r\n    \"model\": \"nano\",\r\n    \"device\": \"cpu\" // CPU만\r\n  }\r\n}", result);

        result = JsonValuePatcher.SetValue(result, ["language"], JsonValue.Create("ko"));
        Assert.StartsWith("{\r\n  // 노트북\r\n  \"language\": \"ko\",\r\n  \"server\"", result);
    }

    [Theory]
    [InlineData("{}", """{ "language": "ko" }""")]
    [InlineData("{ /* 비어 있음 */ }", """{ "language": "ko"  /* 비어 있음 */ }""")]
    public void Empty_object_gets_the_property(string json, string expected)
    {
        Assert.Equal(expected, JsonValuePatcher.SetValue(json, ["language"], JsonValue.Create("ko")));
    }

    [Fact]
    public void Non_object_in_the_way_falls_back_to_rewrite()
    {
        var result = JsonValuePatcher.SetValue("""{"server": null, "language": "ko"}""", ["server", "model"], JsonValue.Create("nano"));
        var parsed = JsonNode.Parse(result)!;
        Assert.Equal("nano", (string?)parsed["server"]!["model"]);
        Assert.Equal("ko", (string?)parsed["language"]);
    }

    [Fact]
    public void Object_value_is_replaced_whole()
    {
        var result = JsonValuePatcher.SetValue("""{"server": {"model": "2.0"}, "x": 1}""", ["server"], JsonNode.Parse("""{"model":"nano"}"""));
        Assert.Equal("nano", (string?)JsonNode.Parse(result)!["server"]!["model"]);
        Assert.Equal(1, (int)JsonNode.Parse(result)!["x"]!);
    }

    [Fact]
    public void Non_ascii_and_quotes_are_written_readably()
    {
        var result = JsonValuePatcher.SetValue("""{"name": "a"}""", ["name"], JsonValue.Create("한국어 \"따옴표\""));
        Assert.Contains("한국어", result);
        Assert.Equal("한국어 \"따옴표\"", (string?)JsonNode.Parse(result)!["name"]);
    }

    [Fact]
    public void Broken_document_is_rejected()
    {
        Assert.ThrowsAny<JsonException>(() => JsonValuePatcher.SetValue("""{ "language": "auto", """ + "\n" + "oops }", ["language"], JsonValue.Create("ko")));
    }
}

public class SettingsSaveTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "voxt-tests-" + Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData("auto", 2.0, "ko")]
    [InlineData("auto", 4.0, "auto")]
    [InlineData("AUTO", 1.0, "ko")]
    [InlineData("en", 1.0, "en")]   // 언어를 고정했으면 짧은 녹음도 그 언어
    [InlineData("ko", 30.0, "ko")]
    public void Language_for_duration(string language, double seconds, string expected)
    {
        var settings = new AppSettings { Language = language };
        Assert.Equal(expected, settings.LanguageFor(seconds));
    }

    [Fact]
    public void Saved_value_is_loaded_back_and_comments_survive()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, """
            {
              // 내 설정
              "server": { "model": "2.0" }
            }
            """);
        Assert.True(SettingsStore.TrySaveValue(path, ["server", "model"], JsonValue.Create("nano"), out var error), error);
        Assert.True(SettingsStore.TrySaveValue(path, ["transcriptMode"], JsonValue.Create("verbatim"), out error), error);
        var loaded = SettingsStore.Load(path, out error);
        Assert.Null(error);
        Assert.Equal("nano", loaded.Server.Model);
        Assert.Equal("verbatim", loaded.TranscriptMode);
        Assert.Contains("// 내 설정", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void Broken_file_is_not_overwritten_on_save()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{ broken");
        Assert.False(SettingsStore.TrySaveValue(path, ["language"], JsonValue.Create("ko"), out var error));
        Assert.NotNull(error);
        Assert.Equal("{ broken", File.ReadAllText(path));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }
}

/// <summary>실제 Run 키 대신 HKCU\Software\voxt-tests-…\ 아래의 임시 키를 쓴다.</summary>
public class AutostartTests : IDisposable
{
    private readonly string _root = @"Software\voxt-tests-" + Guid.NewGuid().ToString("N");
    private const string Exe = @"C:\Apps\voxt\voxt.exe";

    [Fact]
    public void Enable_and_disable()
    {
        var autostart = new Autostart(Exe, _root);
        Assert.Equal(AutostartState.Off, autostart.GetState());
        autostart.Enable();
        Assert.Equal(AutostartState.On, autostart.GetState());
        using (var run = Registry.CurrentUser.OpenSubKey(_root + @"\Run"))
            Assert.Equal("\"C:\\Apps\\voxt\\voxt.exe\"", run!.GetValue("voxt"));
        autostart.Disable();
        Assert.Equal(AutostartState.Off, autostart.GetState());
    }

    [Fact]
    public void Other_path_is_reported_and_replaced_on_enable()
    {
        new Autostart(@"D:\old\voxt.exe", _root).Enable();
        var autostart = new Autostart(Exe, _root);
        Assert.Equal(AutostartState.OtherPath, autostart.GetState());
        autostart.Enable();
        Assert.Equal(AutostartState.On, autostart.GetState());
    }

    [Fact]
    public void Task_manager_disable_is_detected_and_cleared_on_enable()
    {
        var autostart = new Autostart(Exe, _root);
        autostart.Enable();
        using (var approved = Registry.CurrentUser.CreateSubKey(_root + @"\Explorer\StartupApproved\Run"))
            approved.SetValue("voxt", new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 }, RegistryValueKind.Binary);
        Assert.Equal(AutostartState.DisabledInTaskManager, autostart.GetState());

        using (var approved = Registry.CurrentUser.CreateSubKey(_root + @"\Explorer\StartupApproved\Run"))
            approved.SetValue("voxt", new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
        Assert.Equal(AutostartState.On, autostart.GetState());

        using (var approved = Registry.CurrentUser.CreateSubKey(_root + @"\Explorer\StartupApproved\Run"))
            approved.SetValue("voxt", new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
        autostart.Enable();
        Assert.Equal(AutostartState.On, autostart.GetState());
    }

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_root, throwOnMissingSubKey: false);
}
