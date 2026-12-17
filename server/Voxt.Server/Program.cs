using System.Text;
using Voxt.Server;
using Voxt.Server.Advertise;
using Voxt.Server.Asr;
using Voxt.Server.Http;
using Voxt.Server.Pairing;
using Voxt.Server.Update;

// voxt 추론 서버: Cohere Transcribe 2.0(ONNX)으로 음성을 받아쓰는 OpenAI 호환 HTTP 서버 (설계 §6.7, §7.1).
// stdout 첫 줄로 `VOXT_LISTENING port=<포트>`를 알린다. 로그는 stderr.

Console.OutputEncoding = new UTF8Encoding(false);
if (args is ["pair", ..]) return PairCommand.Run(args[1..]);
if (args is ["model-status", ..]) return ModelStatusCommand.Run(args[1..]);
if (args is ["model-delete", ..]) return ModelStatusCommand.Delete(args[1..]);
if (args is ["set-model", ..]) return ModelStatusCommand.SetModel(args[1..]);

ServerOptions opt;
try
{
    opt = ServerOptions.Parse(args);
}
catch (ArgumentException e)
{
    Console.Error.WriteLine($"{e.Message}\n\n{ServerOptions.Usage}");
    return 2;
}
if (opt.Help)
{
    Console.WriteLine(ServerOptions.Usage);
    return 0;
}
if (opt.ShowVersion)
{
    Console.WriteLine(ServerApp.Version);
    return 0;
}

var token = Environment.GetEnvironmentVariable("VOXT_TOKEN") is { Length: > 0 } t ? t : null;
if (token is null && !opt.NoAuth && !opt.Remote)
{
    Console.Error.WriteLine(ServerText.Terminal(
        "VOXT_TOKEN 환경 변수가 필요합니다 (수동 테스트는 --no-auth).",
        "VOXT_TOKEN is required. Use --no-auth for manual testing."));
    return 1;
}

StateDir? state = null;
string? name = null;
if (opt.Remote && !opt.NoAuth)
{
    state = new StateDir(opt.StateDir ?? StateDir.DefaultPath());
    name = string.IsNullOrWhiteSpace(opt.Name) ? Advertiser.DefaultServerName() : opt.Name.Trim();
}

var modelsRoot = opt.ModelsDir ?? ModelStore.DefaultRoot();
bool fake = opt.Model == FakeAsrEngine.Name;
IAsrEngine Create(string model) => fake
    ? new FakeAsrEngine(label: model)
    : new OnnxAsrEngine(model, opt.Device, opt.Threads, new ModelStore(modelsRoot));

// 원격 서버는 앱이 고른 모델(상태 폴더)을 --model보다 앞에 쓰고, 실행 중에 바꿀 수 있다 (설계 §6.7 POST /v1/model)
var startModel = opt.Model;
SwitchableEngine? switchable = null;
if (state is not null && (fake || ModelStore.Find(opt.Model) is not null))
{
    try
    {
        if (state.SavedModel() is { } saved && SwitchableEngine.Choices.Contains(saved) && saved != opt.Model)
        {
            Log.Info($"앱에서 고른 모델을 씁니다: {saved} (--model {opt.Model} 대신)");
            startModel = saved;
        }
    }
    catch (StateFileException e)
    {
        Log.Warn($"고른 모델을 읽지 못해 --model을 씁니다: {e.Message}");
    }
    switchable = new SwitchableEngine(startModel, Create);
}
IAsrEngine engine = switchable ?? Create(opt.Model);

// 원격 서버의 업데이트 (설계 §6.7 POST /v1/update): 폴더를 바꾼 뒤 75로 끝나면 launchd(KeepAlive)가 새 서버를 띄운다
using var updateHttp = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
var updater = state is not null ? ServerUpdater.ForThisProcess(updateHttp) : null;
bool restartForUpdate = false;
Action? stop = null;

Microsoft.AspNetCore.Builder.WebApplication app;
int port;
try
{
    (app, port) = await ServerApp.StartAsync(engine, new HttpOptions(opt.Host, opt.Port, opt.NoAuth ? null : token, opt.MaxBodyMb * 1024L * 1024, state, name,
        switchable is null ? null : new ModelStore(modelsRoot), opt.Hosted ? null : updater, () =>
        {
            restartForUpdate = true;
            stop?.Invoke();
        }, opt.Hosted));
}
catch (Exception e) when (e is IOException or StateFileException or FormatException or UnauthorizedAccessException)
{
    var detail = e is StateFileException stateError ? stateError.Text.ForTerminal : e.Message;
    Console.Error.WriteLine(ServerText.Terminal(
        $"서버를 시작하지 못했습니다: {detail}",
        $"Couldn't start the server: {detail}"));
    return 1;
}
stop = () => app.Lifetime.StopApplication();
Console.Out.WriteLine($"VOXT_LISTENING port={port}");
Console.Out.Flush();
Log.Info($"voxt 서버 {ServerApp.Version}: {opt.Host}:{port}, 모델 {startModel}");

Advertiser? advertiser = null;
var advertiseGate = new Lock();
void Advertise(string model)
{
    lock (advertiseGate)
    {
        advertiser?.Dispose();
        advertiser = null;
        try
        {
            advertiser = Advertiser.Create(name!, state!.ServerId(), port, opt.Host,
                opt.Hosted
                    ? new Dictionary<string, string> { ["v"] = ServerApp.Version, ["model"] = model, ["host"] = "app" }
                    : new Dictionary<string, string> { ["v"] = ServerApp.Version, ["model"] = model });
            advertiser?.Start();
        }
        catch (Exception e)
        {
            // 광고가 안 돼도 주소를 직접 입력하면 쓸 수 있으므로 서버는 계속 띄운다
            Log.Error("mDNS 광고 실패", e);
            advertiser?.Dispose();
            advertiser = null;
        }
    }
}
if (state is not null)
{
    Advertise(startModel);
    // 모델을 바꾸면 TXT의 model도 (찾기 목록에 보이는 모델)
    if (switchable is not null) switchable.Switched += Advertise;
}

engine.StartLoading();
try
{
    await app.WaitForShutdownAsync();
}
finally
{
    lock (advertiseGate) advertiser?.Dispose();
}
if (restartForUpdate)
{
    Log.Info("새 버전으로 다시 시작합니다 (launchd가 띄움)");
    return 75;
}
return 0;

/// <summary>명령줄 옵션. 예전 Python 서버의 옵션을 그대로 받는다 (--dtype는 받기만 한다).</summary>
internal sealed record ServerOptions
{
    public static string Usage => ServerText.Terminal(
        """
        voxt-server [옵션]          음성 인식 서버를 띄운다 (stdout 첫 줄: VOXT_LISTENING port=N)
        voxt-server pair [...]      원격 서버에 기기를 페어링하는 코드 받기 (pair --help)
        voxt-server set-model 모델   원격 서버가 다음 시작부터 쓸 모델 (2.0|nano, 앱의 모델 칸과 같은 값)
        voxt-server model-delete 모델 받은 모델 파일 지우기 [--models-dir 폴더]
        voxt-server model-status [--model] [--device] [--models-dir]
                                    모델을 이 컴퓨터에 다 받아 두었는지와 더 받을 바이트 (JSON 한 줄)

          --model 2.0|nano|fake|폴더  기본값 2.0. 처음 쓰면 Hugging Face에서 받는다. fake: 모델 없는 가짜 엔진 (확인용)
          --device auto|webgpu|cpu    인코더를 돌릴 곳. auto: Mac은 WebGPU, 그 밖은 CPU. 디코더는 늘 CPU
          --threads N                 CPU 추론 스레드 수 (기본값: 코어 수, 최대 8)
          --remote                    원격 서버로 실행: mDNS로 LAN에 알리고 페어링한 기기의 토큰을 받는다
                                      (--host 기본값 0.0.0.0, --port 기본값 8765)
          --hosted                    voxt 앱이 띄운 원격 서버 (Windows의 "같은 네트워크에 공유"). 업데이트 요청을
                                      스스로 하지 않고 stdout으로 앱에 알린다 (VOXT_UPDATE_REQUESTED)
          --name 이름                 원격 서버 이름 (기본값: 컴퓨터 이름)
          --state-dir 폴더            원격 서버의 서버 ID·기기 목록 폴더
          --models-dir 폴더           모델 파일을 받아 둘 폴더
          --host 주소                 기본값 127.0.0.1 (--remote면 0.0.0.0)
          --port N                    0이면 OS가 빈 포트를 고른다. 기본값 0 (--remote면 8765)
          --max-body-mb N             요청 크기 제한 (기본값 16)
          --no-auth                   토큰 확인을 끈다 (수동 테스트용)
          --version

        환경 변수: VOXT_TOKEN(실행별 토큰, --remote가 아니면 필요), HF_ENDPOINT(Hugging Face 미러),
                   VOXT_UPDATE_BASE(원격 서버 업데이트를 받을 곳. 시험용, 기본은 GitHub 최신 릴리스)
        """,
        """
        voxt-server [options]       Start the speech recognition server (first line on stdout: VOXT_LISTENING port=N)
        voxt-server pair [...]      Get a pairing code for the remote server (pair --help)
        voxt-server set-model MODEL Set the remote server model for the next start (2.0|nano)
        voxt-server model-delete MODEL Delete downloaded model files [--models-dir DIR]
        voxt-server model-status [--model] [--device] [--models-dir]
                                    Show whether the model is ready and bytes left to download (one line of JSON)

          --model 2.0|nano|fake|DIR   Default: 2.0. Downloads from Hugging Face on first use. Use fake for testing.
          --device auto|webgpu|cpu    Encoder device. auto uses WebGPU on Mac and CPU elsewhere. The decoder always uses CPU.
          --threads N                 CPU inference threads (default: core count, up to 8)
          --remote                    Advertise on the LAN via mDNS and accept paired device tokens
                                      (defaults: --host 0.0.0.0, --port 8765)
          --hosted                    Remote server started by voxt. Forward update requests to the app on stdout
                                      (VOXT_UPDATE_REQUESTED)
          --name NAME                 Remote server name (default: computer name)
          --state-dir DIR             Store the remote server ID and paired device list here
          --models-dir DIR            Download models here
          --host ADDRESS              Default: 127.0.0.1 (0.0.0.0 with --remote)
          --port N                    Use 0 for an available port. Default: 0 (8765 with --remote)
          --max-body-mb N             Request size limit (default: 16)
          --no-auth                   Skip token checks for manual testing
          --version

        Environment: VOXT_TOKEN (required unless using --remote or --no-auth), HF_ENDPOINT (Hugging Face mirror),
                     VOXT_UPDATE_BASE (remote update source for testing, defaults to the latest GitHub release)
        """);

    public string Model { get; init; } = "2.0";
    public string Device { get; init; } = "auto";
    public int Threads { get; init; } = Math.Clamp(Environment.ProcessorCount, 1, 8);
    public bool Remote { get; init; }
    public bool Hosted { get; init; }
    public string? Name { get; init; }
    public string? StateDir { get; init; }
    public string? ModelsDir { get; init; }
    public string Host { get; init; } = "127.0.0.1";
    public int Port { get; init; }
    public int MaxBodyMb { get; init; } = 16;
    public bool NoAuth { get; init; }
    public bool Help { get; init; }
    public bool ShowVersion { get; init; }

    public static ServerOptions Parse(string[] args)
    {
        var o = new ServerOptions();
        string? host = null;
        int? port = null;
        for (int i = 0; i < args.Length; i++)
        {
            var a = args[i];
            string? inline = null;
            if (a.StartsWith("--", StringComparison.Ordinal) && a.IndexOf('=') is var eq and > 0)
            {
                inline = a[(eq + 1)..];
                a = a[..eq];
            }
            string Value() => inline ?? (i + 1 < args.Length ? args[++i] :
                throw new ArgumentException(ServerText.Terminal($"{a}에 값이 필요합니다.", $"{a} requires a value.")));
            int Int() => int.TryParse(Value(), out var n) ? n :
                throw new ArgumentException(ServerText.Terminal($"{a}는 정수여야 합니다.", $"{a} must be an integer."));
            switch (a)
            {
                case "--model": o = o with { Model = Value() }; break;
                case "--device":
                    var device = Value().ToLowerInvariant();
                    if (device is "cuda" or "mps")
                    {
                        // 예전 Python 서버의 값. 설정 파일에 남아 있을 수 있어 받는다
                        Log.Warn($"--device {device}는 더 쓰지 않습니다. auto로 돌립니다.");
                        device = "auto";
                    }
                    if (device is not ("auto" or "webgpu" or "cpu"))
                        throw new ArgumentException(ServerText.Terminal(
                            $"--device는 auto, webgpu, cpu 중 하나: {device}",
                            $"--device must be auto, webgpu, or cpu: {device}"));
                    o = o with { Device = device };
                    break;
                case "--dtype": Value(); break; // 예전 Python 서버의 옵션 (Mac 서비스 스크립트 호환). 정밀도는 장치에 따라 정해진다
                case "--threads": o = o with { Threads = Math.Max(1, Int()) }; break;
                case "--remote": o = o with { Remote = true }; break;
                case "--hosted": o = o with { Hosted = true }; break;
                case "--name": o = o with { Name = Value() }; break;
                case "--state-dir": o = o with { StateDir = Value() }; break;
                case "--models-dir": o = o with { ModelsDir = Value() }; break;
                case "--host": host = Value(); break;
                case "--port":
                    port = Int();
                    if (port is < 0 or > 65535)
                        throw new ArgumentException(ServerText.Terminal(
                            $"--port는 0~65535: {port}",
                            $"--port must be between 0 and 65535: {port}"));
                    break;
                case "--max-body-mb": o = o with { MaxBodyMb = Math.Max(1, Int()) }; break;
                case "--no-auth": o = o with { NoAuth = true }; break;
                case "-h" or "--help": o = o with { Help = true }; break;
                case "--version": o = o with { ShowVersion = true }; break;
                default:
                    throw new ArgumentException(ServerText.Terminal(
                        $"알 수 없는 옵션: {args[i]}",
                        $"Unknown option: {args[i]}"));
            }
        }
        return o with
        {
            Host = string.IsNullOrEmpty(host) ? (o.Remote ? "0.0.0.0" : "127.0.0.1") : host,
            Port = port ?? (o.Remote ? 8765 : 0),
        };
    }
}
