using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Carrij.Server.Asr;
using Carrij.Server.Http;
using Carrij.Server.Pairing;

namespace Carrij.Server.Tests;

/// <summary>
/// 원격 서버의 모델 고르기·받은 모델 지우기 (설계 §6.7): 페어링한 기기만, 고른 모델은 서버 ID를 잃지 않고 남고, 쓰는 모델은 지우지 못한다.
/// </summary>
public sealed class ModelSwitchTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "carrij-test-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private async Task<(Microsoft.AspNetCore.Builder.WebApplication App, HttpClient Http, string Token, StateDir State, ModelStore Store)> StartAsync()
    {
        var state = new StateDir(Path.Combine(_dir, "state"));
        var store = new ModelStore(Path.Combine(_dir, "models"));
        var engine = new SwitchableEngine("2.0", m => new FakeAsrEngine(0, m));
        engine.StartLoading();
        var (app, port) = await ServerApp.StartAsync(engine, new HttpOptions("127.0.0.1", 0, null, ServerApp.DefaultMaxBody, state, "맥", store));
        var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
        var paired = await http.PostAsync("v1/pair", Json(new { code = state.OpenPairing(), device_name = "PC" }));
        var token = JsonDocument.Parse(await paired.Content.ReadAsStringAsync()).RootElement.GetProperty("token").GetString()!;
        return (app, http, token, state, store);
    }

    private static StringContent Json(object o) => new(JsonSerializer.Serialize(o), Encoding.UTF8, "application/json");

    private static async Task<(int Status, JsonElement Body)> Send(HttpClient http, HttpMethod method, string path, string? token, object? body = null)
    {
        using var req = new HttpRequestMessage(method, path) { Content = body is null ? null : Json(body) };
        if (token is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var res = await http.SendAsync(req);
        var text = await res.Content.ReadAsStringAsync();
        return ((int)res.StatusCode, text.Length > 0 ? JsonDocument.Parse(text).RootElement.Clone() : default);
    }

    [Fact]
    public async Task Only_paired_devices_switch_and_the_choice_survives_without_losing_the_server_id()
    {
        var (app, http, token, state, _) = await StartAsync();
        await using var _a = app;
        var id = state.ServerId();

        Assert.Equal(401, (await Send(http, HttpMethod.Post, "v1/model", null, new { model = "nano" })).Status);
        Assert.Equal(401, (await Send(http, HttpMethod.Post, "v1/model", "someone-else", new { model = "nano" })).Status);
        Assert.Equal(401, (await Send(http, HttpMethod.Delete, "v1/models/nano", null)).Status);
        Assert.Null(state.SavedModel());

        Assert.Equal(400, (await Send(http, HttpMethod.Post, "v1/model", token, new { model = "../x" })).Status);
        var (status, body) = await Send(http, HttpMethod.Post, "v1/model", token, new { model = "nano" });
        Assert.Equal(200, status);
        Assert.True(body.GetProperty("changed").GetBoolean());
        Assert.Equal("nano", (await Send(http, HttpMethod.Get, "health", token)).Body.GetProperty("model").GetString());

        // 다시 시작해도 이 모델로, 서버 ID(앱이 주소가 바뀐 서버를 찾는 열쇠)는 그대로
        var reopened = new StateDir(state.Path);
        Assert.Equal("nano", reopened.SavedModel());
        Assert.Equal(id, reopened.ServerId());
    }

    [Fact]
    public async Task The_model_in_use_cannot_be_deleted_but_another_one_can()
    {
        var (app, http, token, _, store) = await StartAsync();
        await using var _a = app;
        foreach (var spec in ModelStore.Catalog)
        {
            var dir = store.DirectoryFor(spec);
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "tokenizer.json"), new byte[100]);
        }

        var list = (await Send(http, HttpMethod.Get, "v1/models", token)).Body;
        Assert.Equal("2.0", list.GetProperty("current").GetString());
        Assert.Equal(2, list.GetProperty("models").GetArrayLength());

        Assert.Equal(409, (await Send(http, HttpMethod.Delete, "v1/models/2.0", token)).Status);
        Assert.True(Directory.Exists(store.DirectoryFor(ModelStore.Find("2.0")!)));
        var (status, body) = await Send(http, HttpMethod.Delete, "v1/models/nano", token);
        Assert.Equal(200, status);
        Assert.True(body.GetProperty("deleted").GetBoolean());
        Assert.Equal(["2.0"], store.Installed().Select(m => m.Spec.Alias));

        // 바꾼 뒤에는 예전 모델을 지울 수 있다
        await Send(http, HttpMethod.Post, "v1/model", token, new { model = "nano" });
        Assert.Equal(200, (await Send(http, HttpMethod.Delete, "v1/models/2.0", token)).Status);
        Assert.Empty(store.Installed());
    }
}
