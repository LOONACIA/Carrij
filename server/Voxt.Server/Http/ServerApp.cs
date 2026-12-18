using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Voxt.Server.Asr;
using Voxt.Server.Audio;
using Voxt.Server.Pairing;
using Voxt.Server.Update;

namespace Voxt.Server.Http;

/// <summary>서버 설정 중 HTTP에 필요한 것.</summary>
/// <param name="Models">원격 모드에서 받은 모델 목록·지우기(<c>/v1/models</c>)에 쓴다.</param>
/// <param name="Updater">원격 모드에서 스스로 업데이트할 수 있으면 (<c>POST /v1/update</c>). 없으면 501.</param>
/// <param name="RequestRestart">업데이트로 폴더를 바꾼 뒤 서버를 끝내 launchd가 새 서버를 띄우게 한다.</param>
/// <param name="Hosted">voxt 앱이 띄운 서버 (공유). 업데이트 요청은 stdout으로 앱에 알리기만 한다.</param>
internal sealed record HttpOptions(string Host, int Port, string? Token, long MaxBody, StateDir? State = null, string? ServerName = null,
    ModelStore? Models = null, ServerUpdater? Updater = null, Action? RequestRestart = null, bool Hosted = false);

/// <summary>
/// HTTP API (설계 §6.7). OpenAI 호환 <c>POST /v1/audio/transcriptions</c>, <c>GET /health</c>, 원격 모드의 <c>POST /v1/pair</c>.
/// 요청·응답 형식은 예전 Python 서버와 같다.
/// </summary>
internal static class ServerApp
{
    /// <summary>5분 16kHz mono PCM16 WAV는 약 9.6MB.</summary>
    public const long DefaultMaxBody = 16 * 1024 * 1024;
    public const int PairMaxBody = 4096;
    private const string PairPath = "/v1/pair";
    private const int MinSamples = 16_000 / 10; // 0.1초 미만은 모델을 돌리지 않는다

    public static readonly HashSet<string> Languages = ["ar", "de", "el", "en", "es", "fr", "it", "ja", "ko", "nl", "pl", "pt", "vi", "zh"];

    private static readonly JsonSerializerOptions JsonOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>포트를 열고 받기 시작한다. 모델 로딩과 무관하게 곧바로 돌아온다 (앱이 포트를 먼저 받아 상태를 확인하도록).</summary>
    public static async Task<(WebApplication App, int Port)> StartAsync(IAsrEngine engine, HttpOptions options)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [] });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Limits.MaxRequestBodySize = options.MaxBody + 1024 * 1024;
            // 앱의 상태 확인 주기(5초)보다 넉넉히. 앱은 2초 넘게 쉰 연결을 다시 쓰지 않는다
            k.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(30);
            k.Listen(ParseHost(options.Host), options.Port);
        });
        builder.Services.Configure<FormOptions>(f =>
        {
            // 업로드 파일이 디스크 임시 파일로 넘어가지 않도록 메모리 기준을 요청 크기 제한보다 크게 둔다
            f.MemoryBufferThreshold = (int)Math.Min(int.MaxValue, options.MaxBody + 1024 * 1024);
            f.MultipartBodyLengthLimit = options.MaxBody + 1024 * 1024;
        });
        var app = builder.Build();
        Configure(app, engine, options);
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return (app, new Uri(address.Replace("://+", "://localhost").Replace("://*", "://localhost")).Port);
    }

    private static IPAddress ParseHost(string host) => host switch
    {
        "" or "0.0.0.0" or "*" => IPAddress.Any,
        "localhost" => IPAddress.Loopback,
        _ => IPAddress.Parse(host),
    };

    public static string Version { get; } = typeof(ServerApp).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
        .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "0";

    private static void Configure(WebApplication app, IAsrEngine engine, HttpOptions options)
    {
        var state = options.State;
        string? serverId = state?.ServerId();
        int transcribing = 0; // 받아쓰는 중인 요청 수: 업데이트는 이것이 0일 때 서버를 끝낸다
        byte[]? expected = options.Token is null ? null : Encoding.ASCII.GetBytes($"Bearer {options.Token}");

        bool Authorized(string auth)
        {
            var bytes = Encoding.UTF8.GetBytes(auth);
            if (expected is not null && CryptographicOperations.FixedTimeEquals(bytes, expected)) return true;
            return state is not null && auth.StartsWith("Bearer ", StringComparison.Ordinal) && state.Verify(auth[7..]) is not null;
        }

        // 모든 요청의 토큰을 확인하고, 본문을 읽기 전에 크기를 제한한다.
        // 통과하는 토큰: 실행별 토큰(VOXT_TOKEN) 또는 상태 폴더에 등록된 기기 토큰. 둘 다 없으면 확인하지 않는다 (--no-auth).
        // 원격 모드면 POST /v1/pair만 토큰 없이 받는다.
        app.Use(async (ctx, next) =>
        {
            var req = ctx.Request;
            bool pairing = state is not null && HttpMethods.IsPost(req.Method) && req.Path == PairPath;
            long maxBody = pairing ? PairMaxBody : options.MaxBody;
            if ((expected is not null || state is not null) && !pairing && !Authorized(req.Headers.Authorization.ToString()))
            {
                await Error(ctx, 401, new(
                    "토큰이 없거나 틀렸습니다.",
                    "Missing or invalid token."), "unauthorized");
                return;
            }
            if (HttpMethods.IsPost(req.Method) || HttpMethods.IsPut(req.Method) || HttpMethods.IsPatch(req.Method))
            {
                if (req.ContentLength is not { } size)
                {
                    await Error(ctx, 411, new(
                        "Content-Length가 필요합니다.",
                        "Content-Length is required."), "length_required");
                    return;
                }
                if (size > maxBody)
                {
                    var limit = maxBody >= 1024 * 1024 ? $"{maxBody / (1024 * 1024)}MB" : $"{maxBody}B";
                    await Error(ctx, 413, new(
                        $"요청이 너무 큽니다 (최대 {limit}).",
                        $"The request is too large (maximum {limit})."), "request_too_large");
                    return;
                }
            }
            try
            {
                await next(ctx);
            }
            catch (Exception ex) when (!ctx.Response.HasStarted)
            {
                Log.Error($"{req.Method} {req.Path} 처리 실패", ex);
                await Error(ctx, 500, new(
                    "서버 내부 오류입니다. 서버 로그를 확인하세요.",
                    "Internal server error. Check the server logs."), "server_error");
                return;
            }
            if (ctx.Response.StatusCode is 404 or 405 && !ctx.Response.HasStarted)
                await Error(ctx, ctx.Response.StatusCode, ctx.Response.StatusCode == 404
                    ? new("요청한 경로를 찾을 수 없습니다.", "Not Found", Legacy: "Not Found")
                    : new("허용되지 않는 요청 방식입니다.", "Method Not Allowed", Legacy: "Method Not Allowed"),
                    "invalid_request_error");
        });

        app.MapGet("/health", (HttpContext ctx) =>
        {
            var h = engine.Health();
            var body = new JsonObject
            {
                ["status"] = h.Status, ["model"] = h.Model, ["device"] = h.Device, ["dtype"] = h.Dtype,
                ["load_s"] = h.LoadS, ["error"] = h.Error?.ForRequest(AcceptLanguage(ctx)), ["version"] = Version,
            };
            if (h.Download is { } d) body["download"] = new JsonObject { ["done"] = d.Done, ["total"] = d.Total };
            if (state is not null)
            {
                body["server_id"] = serverId;
                body["server_name"] = options.ServerName;
                // 이 서버를 어떻게 업데이트하는지 (설계 §6.7): 스스로(launchd Mac), 띄운 앱의 업데이트로, 서버 컴퓨터에서 손으로
                body["update"] = options.Updater is not null ? "self" : options.Hosted ? "app" : "manual";
            }
            return Json(ctx, 200, body);
        });

        if (state is not null)
        {
            app.MapPost(PairPath, async (HttpContext ctx) =>
            {
                string? code = null, deviceName = null, previousId = null;
                try
                {
                    if (await JsonNode.ParseAsync(ctx.Request.Body) is JsonObject req)
                    {
                        code = Str(req, "code");
                        deviceName = Str(req, "device_name");
                        previousId = Str(req, "previous_device_id"); // 다시 페어링하는 기기가 전에 받은 device_id. 옛 앱은 보내지 않는다
                    }
                }
                catch (Exception e) when (e is JsonException or InvalidOperationException) // 잘못된 JSON·UTF-8
                {
                }
                if (code is null)
                {
                    await Error(ctx, 400, new(
                        "요청 형식이 잘못됐습니다: code",
                        "Invalid request: code"), "invalid_request_error");
                    return;
                }
                try
                {
                    var (token, device) = state.Pair(code, deviceName ?? "", previousId ?? "", AcceptLanguage(ctx));
                    Log.Info($"페어링 완료: {device.Name} ({device.Id})");
                    await Json(ctx, 200, new JsonObject
                    {
                        ["token"] = token, ["device_id"] = device.Id, ["server_id"] = serverId, ["server_name"] = options.ServerName,
                    });
                }
                catch (PairingException e)
                {
                    Log.Warn($"페어링 거부: {e.Type}");
                    await Error(ctx, e.Status, e.Text, e.Type);
                }
            });

            // 앱의 "연결 끊기": 요청한 기기 자신의 페어링만 지운다 (토큰으로 누구인지 안다. 다른 기기는 지울 수 없다).
            // 옛 서버에는 없다: 앱은 404면 이 PC에서만 잊고 "Mac에서 pair --remove"를 안내한다
            app.MapDelete(PairPath, async (HttpContext ctx) =>
            {
                var auth = ctx.Request.Headers.Authorization.ToString();
                if (!auth.StartsWith("Bearer ", StringComparison.Ordinal) || state.Verify(auth[7..]) is not { } deviceId)
                {
                    await Error(ctx, 400, new(
                        "페어링한 기기의 토큰으로만 연결을 끊을 수 있습니다.",
                        "Only a paired device can disconnect."), "not_a_device");
                    return;
                }
                state.RemoveDeviceById(deviceId);
                Log.Info($"기기가 연결을 끊었습니다: {deviceId}");
                await Json(ctx, 200, new JsonObject { ["device_id"] = deviceId, ["removed"] = true });
            });
        }

        // 원격 서버 업데이트 (설계 §6.7): 정해 둔 곳(최신 릴리스)에서 받아 폴더째 바꾸고 끝나면 launchd가 새 서버를 띄운다.
        // 토큰이 있어야 한다 (위의 확인). 옛 서버에는 없다: 앱은 404면 Mac에서 실행할 명령을 복사하게 한다
        if (state is not null)
        {
            app.MapPost("/v1/update", async (HttpContext ctx) =>
            {
                if (options.Hosted)
                {
                    // 앱이 띄운 서버: 그 PC의 앱에 알리기만 한다. 실제 업데이트는 그 PC에서 누를 때 (앱이 서버와 함께 바뀐다)
                    var auth = ctx.Request.Headers.Authorization.ToString();
                    var deviceId = auth.StartsWith("Bearer ", StringComparison.Ordinal) ? state.Verify(auth[7..]) : null;
                    var device = deviceId is null ? null : state.Devices().FirstOrDefault(d => d.Id == deviceId)?.Name;
                    var who = string.IsNullOrWhiteSpace(device) ? "" : device.ReplaceLineEndings(" ");
                    Log.Info($"업데이트 요청 ({who}): 이 서버를 띄운 앱에 알립니다");
                    lock (Console.Out)
                    {
                        Console.Out.WriteLine($"VOXT_UPDATE_REQUESTED name={who}");
                        Console.Out.Flush();
                    }
                    await Json(ctx, 202, new JsonObject { ["status"] = "notified", ["version"] = Version });
                    return;
                }
                if (options.Updater is not { } updater)
                {
                    await Error(ctx, 501, new(
                        "이 서버는 앱에서 업데이트할 수 없습니다 (Mac에 서비스로 설치한 서버만). 서버 컴퓨터에서 설치 명령을 다시 실행하세요.",
                        "Only Mac servers installed as a service can update from the app. Run the installation command again on the server."),
                        "update_unsupported");
                    return;
                }
                if (Volatile.Read(ref transcribing) > 0)
                {
                    await Error(ctx, 409, new(
                        "받아쓰는 중입니다. 잠시 뒤 다시 하세요.",
                        "The server is transcribing. Try again shortly."), "busy");
                    return;
                }
                if (!updater.TryBegin())
                {
                    await Error(ctx, 409, new(
                        "이미 업데이트하는 중입니다.",
                        "An update is already in progress."), "update_in_progress");
                    return;
                }
                try
                {
                    Log.Info($"업데이트 요청: 최신 릴리스를 받습니다 (지금 {Version})");
                    // 앱이 기다리다 끊어도 받던 것은 끝낸다 (중간에 멈추면 .new만 남고 설치 폴더는 그대로지만, 다시 받아야 한다)
                    var outcome = await updater.UpdateAsync(Version, CancellationToken.None);
                    if (outcome is UpdateOutcome.Updated u)
                    {
                        Log.Info($"업데이트: {u.From} → {u.To}. 응답 뒤 끝내면 launchd가 새 서버를 띄웁니다");
                        ctx.Response.OnCompleted(() =>
                        {
                            _ = Task.Run(async () =>
                            {
                                // 받아쓰던 요청은 끝내고 내려간다 (길어도 30초)
                                for (int i = 0; i < 300 && Volatile.Read(ref transcribing) > 0; i++) await Task.Delay(100);
                                options.RequestRestart?.Invoke();
                            });
                            return Task.CompletedTask;
                        });
                        await Json(ctx, 202, new JsonObject { ["status"] = "updating", ["from"] = u.From, ["to"] = u.To });
                    }
                    else if (outcome is UpdateOutcome.Current c)
                    {
                        Log.Info($"업데이트: 최신 릴리스({c.Latest})가 지금보다 새것이 아닙니다");
                        await Json(ctx, 200, new JsonObject { ["status"] = "current", ["version"] = Version, ["latest"] = c.Latest });
                    }
                }
                catch (UpdateFailedException e)
                {
                    Log.Error($"업데이트 실패: {e.Message}", e.InnerException);
                    await Error(ctx, 502, e.Text, "update_failed");
                }
                finally
                {
                    updater.End();
                }
            });
        }

        // 원격 서버의 모델 고르기·받은 모델 지우기 (설계 §6.7). 페어링한 기기 토큰이 있어야 한다 (위의 확인). 옛 서버에는 없다: 앱은 404를 "서버 업데이트 필요"로 본다
        if (state is not null && engine is SwitchableEngine switchable)
        {
            app.MapPost("/v1/model", async (HttpContext ctx) =>
            {
                string? model = null;
                try
                {
                    if (await JsonNode.ParseAsync(ctx.Request.Body) is JsonObject req) model = Str(req, "model");
                }
                catch (Exception e) when (e is JsonException or InvalidOperationException)
                {
                }
                if (model is null || !SwitchableEngine.Choices.Contains(model, StringComparer.OrdinalIgnoreCase))
                {
                    await Error(ctx, 400, new(
                        $"모델은 {string.Join(", ", SwitchableEngine.Choices)} 중 하나여야 합니다.",
                        $"Choose one of these models: {string.Join(", ", SwitchableEngine.Choices)}."), "invalid_model");
                    return;
                }
                model = SwitchableEngine.Choices.First(c => string.Equals(c, model, StringComparison.OrdinalIgnoreCase));
                try
                {
                    state.SaveModel(model); // 다시 시작해도 이 모델로
                }
                catch (Exception e) when (e is StateFileException or IOException or UnauthorizedAccessException)
                {
                    Log.Error($"고른 모델을 저장하지 못했습니다: {e.Message}");
                    await Error(ctx, 500, new(
                        "서버가 설정 파일에 쓰지 못했습니다. 서버 로그를 확인하세요.",
                        "Couldn't save the server settings. Check the server logs."), "state_broken");
                    return;
                }
                bool changed = switchable.Switch(model);
                await Json(ctx, 200, new JsonObject { ["model"] = model, ["status"] = switchable.Status, ["changed"] = changed });
            });

            if (options.Models is { } store)
            {
                app.MapGet("/v1/models", (HttpContext ctx) =>
                {
                    var installed = store.Installed();
                    return Json(ctx, 200, new JsonObject
                    {
                        ["current"] = switchable.Model,
                        ["choices"] = new JsonArray([.. SwitchableEngine.Choices.Select(c => (JsonNode)c)]),
                        ["models"] = new JsonArray([.. installed.Select(m => (JsonNode)new JsonObject
                        {
                            ["model"] = m.Spec.Alias,
                            ["bytes"] = m.Bytes,
                            ["in_use"] = string.Equals(m.Spec.Alias, switchable.Model, StringComparison.OrdinalIgnoreCase),
                        })]),
                    });
                });

                app.MapDelete("/v1/models/{model}", async (HttpContext ctx, string model) =>
                {
                    if (ModelStore.Find(model) is not { } spec || !SwitchableEngine.Choices.Contains(spec.Alias))
                    {
                        await Error(ctx, 400, new(
                            $"모델은 {string.Join(", ", SwitchableEngine.Choices)} 중 하나여야 합니다.",
                            $"Choose one of these models: {string.Join(", ", SwitchableEngine.Choices)}."), "invalid_model");
                        return;
                    }
                    if (string.Equals(spec.Alias, switchable.Model, StringComparison.OrdinalIgnoreCase))
                    {
                        await Error(ctx, 409, new(
                            "지금 쓰는 모델은 지울 수 없습니다. 다른 모델로 바꾼 뒤 지우세요.",
                            "Switch to another model before deleting the current one."), "model_in_use");
                        return;
                    }
                    bool deleted;
                    try
                    {
                        deleted = store.Delete(spec);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        Log.Warn($"받은 모델을 지우지 못했습니다: {spec.Alias}: {e.Message}");
                        await Error(ctx, 500, new(
                            "모델 파일을 지우지 못했습니다 (바꾼 직전이면 잠시 뒤 다시). 서버 로그를 확인하세요.",
                            "Couldn't delete model files. If you just switched models, try again shortly. Check the server logs."), "delete_failed");
                        return;
                    }
                    await Json(ctx, 200, new JsonObject { ["model"] = spec.Alias, ["deleted"] = deleted });
                });
            }
        }

        app.MapPost("/v1/audio/transcriptions", async (HttpContext ctx) =>
        {
            var requestId = ctx.Request.Headers["X-Request-Id"].FirstOrDefault() ?? "-";
            if (!ctx.Request.HasFormContentType)
            {
                await Error(ctx, 400, new(
                    "요청 형식이 잘못됐습니다: file",
                    "Invalid request: file"), "invalid_request_error");
                return;
            }
            IFormCollection form;
            try
            {
                form = await ctx.Request.ReadFormAsync(ctx.RequestAborted);
            }
            catch (Microsoft.AspNetCore.Http.BadHttpRequestException e)
            {
                // 본문이 크기 제한을 넘었거나 도중에 끊겼다 (서버 오류가 아니다)
                await Error(ctx, e.StatusCode == 413 ? 413 : 400, new(
                    $"요청을 읽지 못했습니다: {e.Message}",
                    $"Couldn't read the request: {e.Message}"), "invalid_request_error");
                return;
            }
            catch (Exception e) when (e is InvalidDataException or IOException && !ctx.RequestAborted.IsCancellationRequested)
            {
                // 경계가 없거나 본문이 중간에 끝난 multipart
                await Error(ctx, 400, new(
                    $"multipart 형식이 잘못됐습니다: {e.Message}",
                    $"Invalid multipart data: {e.Message}"), "invalid_request_error");
                return;
            }
            var file = form.Files.GetFile("file");
            if (file is null)
            {
                await Error(ctx, 400, new(
                    "요청 형식이 잘못됐습니다: file",
                    "Invalid request: file"), "invalid_request_error");
                return;
            }
            // model 필드는 OpenAI 호환용으로 받기만 한다. 서버는 로딩된 모델 하나만 쓴다
            var language = (form["language"].FirstOrDefault() is { Length: > 0 } l ? l : "auto").Trim().ToLowerInvariant();
            var mode = form["transcript_mode"].FirstOrDefault() ?? "clean";
            var format = form["response_format"].FirstOrDefault() ?? "json";
            if (language != "auto" && !Languages.Contains(language))
            {
                await Error(ctx, 400, new(
                    $"지원하지 않는 language: {language}",
                    $"Unsupported language: {language}"), "invalid_request_error");
                return;
            }
            if (mode is not ("clean" or "verbatim"))
            {
                await Error(ctx, 400, new(
                    $"transcript_mode는 clean 또는 verbatim: {mode}",
                    $"transcript_mode must be clean or verbatim: {mode}"), "invalid_request_error");
                return;
            }
            if (format is not ("json" or "verbose_json" or "text"))
            {
                await Error(ctx, 400, new(
                    $"지원하지 않는 response_format: {format}",
                    $"Unsupported response_format: {format}"), "invalid_request_error");
                return;
            }
            if (engine.Status != "ready")
            {
                await Error(ctx, 503, new(
                    $"모델이 준비되지 않았습니다 ({engine.Status}).",
                    $"The model isn't ready ({engine.Status})."), "model_not_ready");
                return;
            }

            float[] audio;
            try
            {
                using var ms = new MemoryStream((int)file.Length);
                await file.CopyToAsync(ms, ctx.RequestAborted);
                audio = WavDecoder.Decode(ms.GetBuffer().AsSpan(0, (int)ms.Length));
            }
            catch (AudioDecodeException e)
            {
                await Error(ctx, 400, e.Text, "invalid_audio");
                return;
            }
            double duration = audio.Length / 16000.0;
            Transcription result;
            Interlocked.Increment(ref transcribing);
            try
            {
                result = audio.Length < MinSamples
                    ? new Transcription("", 0)
                    : await Task.Run(() => engine.Transcribe(audio, language, mode, ctx.RequestAborted));
            }
            catch (InvalidOperationException) when (engine.Status != "ready") // 기다리는 사이 모델을 바꿨다
            {
                await Error(ctx, 503, new(
                    $"모델이 준비되지 않았습니다 ({engine.Status}).",
                    $"The model isn't ready ({engine.Status})."), "model_not_ready");
                return;
            }
            catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
            {
                Log.Info($"요청 {requestId}: 오디오 {duration:0.0}초, 앱이 기다리지 않아 받아쓰기를 멈춤");
                return;
            }
            finally
            {
                Interlocked.Decrement(ref transcribing);
            }
            // 받아쓴 내용은 로그에 남기지 않는다
            Log.Info($"요청 {requestId}: 오디오 {duration:0.0}초, 처리 {result.ProcessingS:0.00}초, language={language}, mode={mode}, {result.Text.Length}자");

            ctx.Response.Headers["x-request-id"] = requestId;
            if (format == "text")
            {
                ctx.Response.ContentType = "text/plain; charset=utf-8";
                await ctx.Response.WriteAsync(result.Text);
                return;
            }
            await Json(ctx, 200, new JsonObject
            {
                ["text"] = result.Text,
                ["duration"] = Math.Round(duration, 2),
                ["language"] = language,
                ["transcript_mode"] = mode,
                ["model"] = engine.Health().Model,
                ["processing_ms"] = (int)Math.Round(result.ProcessingS * 1000),
            });
        });
    }

    private static string? Str(JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static Task Json(HttpContext ctx, int status, JsonObject body)
    {
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/json";
        return ctx.Response.WriteAsync(body.ToJsonString(JsonOptions));
    }

    private static string? AcceptLanguage(HttpContext ctx) =>
        ctx.Request.Headers.AcceptLanguage is { Count: > 0 } values ? values.ToString() : null;

    private static Task Error(HttpContext ctx, int status, ServerText message, string type) =>
        Json(ctx, status, new JsonObject
        {
            ["error"] = new JsonObject
            {
                ["message"] = message.ForRequest(AcceptLanguage(ctx)),
                ["type"] = type,
                ["code"] = status,
            },
        });
}
