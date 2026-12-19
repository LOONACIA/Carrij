using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.EP.WebGpu;
using Microsoft.ML.OnnxRuntime.Tensors;
using SessionOptions = Microsoft.ML.OnnxRuntime.SessionOptions;

namespace Carrij.Server.Asr;

/// <summary>
/// Cohere Transcribe 2.0 ONNX 변환본(onnx-community)을 ONNX Runtime으로 돌린다 (설계 §7.1).
/// 인코더는 WebGPU(q4f16) 또는 CPU(q4), 디코더는 늘 CPU(q4, accuracy_level 4).
/// 35초를 넘으면 끝 5초에서 가장 조용한 0.1초 지점에서 나눠 차례로 받아쓰고 공백으로 잇는다.
/// </summary>
internal sealed class OnnxAsrEngine : IAsrEngine
{
    private const int MaxChunk = 35 * 16_000, BoundarySearch = 5 * 16_000, EnergyWindow = 1_600;
    private const int MaxLength = 512; // generation_config.json: 프롬프트 포함 최대 토큰 수

    private readonly string _model; // 별칭(2.0·nano) 또는 모델 폴더
    private readonly string _requestedDevice;
    private readonly int _threads;
    private readonly ModelStore _store;
    private readonly SemaphoreSlim _lock = new(1, 1);
    // Run에 넘기는 RunOptions는 붙잡아 둔다. 호출마다 new로 넘기면 네이티브 호출 중에 GC가 정리해 프로세스가 죽을 수 있다 (2026-12 시험에서 0xC0000005)
    private readonly RunOptions _runOptions = new();
    private readonly Frontend _frontend = new();
    /// <summary>모델을 바꾸면(<see cref="SwitchableEngine"/>) 받던 것을 멈춘다. 받은 만큼은 .part로 남아 다음에 이어 받는다.</summary>
    private readonly CancellationTokenSource _loadCts = new();
    private volatile bool _disposed;

    private InferenceSession? _enc, _dec;
    private Tokenizer? _tok;
    private string[] _pastNames = [];
    private long[][] _pastShapes = [];
    private string[] _decOutputNames = [];
    private int[] _pastIndex = [];
    private volatile string _status = "loading";
    private ServerText? _error;
    private string? _device, _dtype, _modelName;
    private double? _loadS;

    public OnnxAsrEngine(string model, string device, int threads, ModelStore store)
    {
        _model = model;
        _requestedDevice = device;
        _threads = threads;
        _store = store;
        _modelName = ModelStore.Find(model)?.Name ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(model));
    }

    public string Status => _status;

    /// <summary>
    /// 인코더를 WebGPU로 돌리려는지. auto: Mac은 WebGPU(Metal), Windows는 시스템에 Vulkan 로더가 있으면 WebGPU(Vulkan) (설계 §4.1).
    /// x64 서버가 ARM PC에서 에뮬레이션으로 돌면 CPU. WebGPU면 인코더 q4f16, 아니면 q4를 받는다.
    /// </summary>
    public static bool WantsWebGpu(string device) => device switch
    {
        "webgpu" => true,
        "cpu" => false,
        _ => OperatingSystem.IsMacOS()
             || (OperatingSystem.IsWindows() && RuntimeInformation.OSArchitecture == Architecture.X64 && File.Exists(WindowsVulkanLoader)),
    };

    /// <summary>GPU 드라이버가 설치하는 Vulkan 로더. Windows에서는 WebGPU를 D3D12가 아니라 Vulkan으로 돌린다 (설계 §4.1).</summary>
    private static string WindowsVulkanLoader => Path.Combine(Environment.SystemDirectory, "vulkan-1.dll");

    public void StartLoading() => new Thread(Load) { Name = "model-loader", IsBackground = true }.Start();

    private void Load()
    {
        var sw = Stopwatch.StartNew();
        try
        {
            bool webGpu = WantsWebGpu(_requestedDevice);
            OrtEpDevice? gpu = webGpu ? FindUsableWebGpu() : null;
            if (webGpu && gpu is null)
            {
                if (_requestedDevice == "webgpu")
                    throw new ModelException(new(
                        "WebGPU 장치를 찾지 못했습니다 (--device webgpu).",
                        "No WebGPU device found (--device webgpu)."));
                Log.Warn("WebGPU 장치를 찾지 못해 CPU로 돌립니다");
            }

            if (gpu is not null && _requestedDevice != "webgpu")
            {
                // auto: GPU에서 열거나 첫 추론이 실패하면(드라이버, 셰이더 컴파일 등) CPU로 다시
                try
                {
                    LoadOn(gpu);
                }
                catch (Exception ex) when (ex is not (ModelException or OperationCanceledException))
                {
                    Log.Warn($"GPU로 불러오지 못해 CPU로 돌립니다: {ex.GetType().Name}: {ex.Message}");
                    DisposeSessions();
                    LoadOn(null);
                }
            }
            else
            {
                LoadOn(gpu);
            }
            _loadS = sw.Elapsed.TotalSeconds;
            if (_disposed)
            {
                DisposeSessions(); // 로딩 중에 다른 모델로 바꿨다
                return;
            }
            _status = "ready";
            Log.Info($"모델 준비 완료: {_modelName} ({_device}, {_dtype}) {_loadS:0.0}초");
            if (_device == "webgpu") DeleteCpuEncoder();
        }
        catch (OperationCanceledException) when (_disposed)
        {
            Log.Info($"모델 로딩을 멈춤 (다른 모델로 바꿈): {_modelName}");
        }
        catch (Exception ex)
        {
            if (_disposed) return;
            var detail = $"{ex.GetType().Name}: {ex.Message}";
            _error = ex is ModelException modelError ? modelError.Text : new ServerText(detail, detail);
            _status = "error";
            Log.Error("모델 로딩 실패", ex);
        }
    }

    /// <summary>
    /// GPU로 잘 돌면 받아 둔 CPU용 인코더(0.1.0의 Windows는 CPU로 돌았다)를 지운다. CPU로 내려갔을 때는 GPU용을 지우지 않는다:
    /// 지우면 다음 시작에서 GPU를 다시 시도할 때마다 받는다. 실패해도 받아쓰기에는 지장이 없다.
    /// </summary>
    private void DeleteCpuEncoder()
    {
        if (ModelStore.Find(_model) is not { } spec) return; // 개발용 폴더는 건드리지 않는다
        try
        {
            _store.DeleteUnusedEncoders(spec, _dtype!);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"쓰지 않는 인코더를 지우지 못했습니다: {ex.Message}");
        }
    }

    /// <summary>모델을 받고(없으면) 세션을 열어 한 번 돌려 본다. gpu가 null이면 인코더도 CPU.</summary>
    private void LoadOn(OrtEpDevice? gpu)
    {
        var encVariant = gpu is not null ? "q4f16" : "q4";
        var dir = ResolveModelDirectory(encVariant);
        _tok = new Tokenizer(Path.Combine(dir, "tokenizer.json"));
        var encPath = Path.Combine(dir, "onnx", $"encoder_model_{encVariant}.onnx");
        var decPath = Path.Combine(dir, "onnx", "decoder_model_merged_q4.onnx");
        // GPU에서는 accuracy_level을 쓰지 않으므로 원본 그대로
        _enc = Open(gpu is null ? Patched(encPath) : encPath, gpu);
        _dec = Open(Patched(decPath), null);
        _device = gpu is not null ? "webgpu" : "cpu";
        _dtype = encVariant;
        Log.Info(gpu is not null
            ? $"인코더: WebGPU ({gpu.HardwareDevice.Vendor} {gpu.HardwareDevice.Type}{(OperatingSystem.IsWindows() ? ", Vulkan" : "")}), 디코더: CPU {_threads}스레드"
            : $"인코더·디코더: CPU {_threads}스레드");

        if (_dec.InputMetadata["encoder_hidden_states"].ElementDataType != TensorElementType.Float)
                throw new ModelException(new(
                    "디코더는 float32 입력(q4)이어야 합니다.",
                    "The decoder requires float32 input (q4)."));
            _pastNames = _dec.InputNames.Where(n => n.StartsWith("past_key_values.", StringComparison.Ordinal)).ToArray();
            _pastShapes = _pastNames.Select(n =>
            {
                var d = _dec.InputMetadata[n].Dimensions;
                return new long[] { 1, d[1], 0, d[3] };
            }).ToArray();
            _decOutputNames = _dec.OutputNames.ToArray();
            // present.* 출력을 다음 호출의 past_key_values.* 입력으로
            _pastIndex = _pastNames.Select(n => Array.IndexOf(_decOutputNames, "present." + n["past_key_values.".Length..])).ToArray();
            if (_pastIndex.Any(i => i < 0))
                throw new ModelException(new(
                    "디코더의 present.* 출력이 past_key_values.* 입력과 맞지 않습니다.",
                    "The decoder’s present.* outputs do not match its past_key_values.* inputs."));

        // 첫 추론은 느리므로(WebGPU 셰이더 컴파일 등) 무음 1초로 미리 한 번 돌린다
        Run(new float[16_000], "ko", "clean", CancellationToken.None);
    }

    /// <summary>별칭이면 받아 둔 폴더(없으면 받는다), 아니면 그 폴더 (개발용: 직접 받아 둔 변환본).</summary>
    private string ResolveModelDirectory(string encVariant)
    {
        if (ModelStore.Find(_model) is { } spec)
            return _store.EnsureAsync(spec, encVariant, _loadCts.Token).GetAwaiter().GetResult();
        if (Directory.Exists(Path.Combine(_model, "onnx"))) return _model;
        throw new ModelException(new(
            $"모델을 찾을 수 없습니다: {_model} (2.0, nano 또는 onnx/와 tokenizer.json이 있는 폴더)",
            $"Model not found: {_model}. Choose 2.0, nano, or a folder containing onnx/ and tokenizer.json."));
    }

    /// <summary>accuracy_level을 4로 바꾼 그래프 사본 (<c>*.a4.onnx</c>). 외부 데이터 파일을 같은 폴더에서 찾으므로 옆에 둔다.</summary>
    private static string Patched(string path)
    {
        var patched = Path.ChangeExtension(path, ".a4.onnx");
        if (File.Exists(patched) && File.GetLastWriteTimeUtc(patched) >= File.GetLastWriteTimeUtc(path)) return patched;
        var bytes = OnnxPatch.SetMatMulNBitsAccuracy(File.ReadAllBytes(path), out int count);
        var tmp = $"{patched}.{Environment.ProcessId}.tmp"; // 서버 두 개가 동시에 만들어도 부딪히지 않게
        File.WriteAllBytes(tmp, bytes);
        File.Move(tmp, patched, overwrite: true);
        Log.Info($"{Path.GetFileName(path)}: MatMulNBits {count}개에 accuracy_level {OnnxPatch.AccuracyLevel}");
        return patched;
    }

    private static readonly Lock WebGpuGate = new();
    private static bool _webGpuRegistered;

    /// <summary>
    /// 쓸 수 있는 WebGPU 장치. 플러그인이 장치를 알려도 어댑터를 잡지 못할 수 있어(Vulkan 로더만 있고 GPU가 없는 원격 데스크톱·가상 머신)
    /// 작은 모델(<see cref="WebGpuProbe"/>)로 세션을 열어 본다 (약 0.3초). 모델을 받기 전에 장치를 정해 쓰지 않을 인코더를 받지 않게 한다.
    /// </summary>
    public static OrtEpDevice? FindUsableWebGpu()
    {
        if (FindWebGpu() is not { } gpu) return null;
        try
        {
            using var so = new SessionOptions { LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR };
            so.AppendExecutionProvider(OrtEnv.Instance(), [gpu], GpuOptions);
            using var probe = new InferenceSession(WebGpuProbe.Model, so);
            return gpu;
        }
        catch (OnnxRuntimeException ex)
        {
            Log.Warn($"WebGPU 장치를 쓸 수 없습니다: {ex.Message.Split('\n')[0]}");
            return null;
        }
    }

    private static OrtEpDevice? FindWebGpu()
    {
        try
        {
            var env = OrtEnv.Instance();
            lock (WebGpuGate)
            {
                if (!_webGpuRegistered)
                {
                    // Dawn은 vulkan-1.dll을 이름만으로 찾다가 실패한다(오류 87). 시스템 로더를 먼저 올려 두면 그것을 쓴다
                    if (OperatingSystem.IsWindows() && File.Exists(WindowsVulkanLoader)) NativeLibrary.Load(WindowsVulkanLoader);
                    env.RegisterExecutionProviderLibrary("webgpu_ep", WebGpuEp.GetLibraryPath());
                    _webGpuRegistered = true;
                }
            }
            return env.GetEpDevices().FirstOrDefault(d => d.EpName == WebGpuEp.GetEpName());
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or FileNotFoundException)
        {
            Log.Warn($"WebGPU를 불러오지 못했습니다: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Windows는 Dawn의 D3D12 백엔드를 쓰지 않는다: 플러그인에 든 DXC(dxil.dll 없음)로 셰이더 컴파일이 실패하고,
    /// Agility SDK가 켜지지 않는 PC에서는 프로세스가 끝난다. Vulkan은 둘 다 거치지 않는다 (결정 기록, 2026-12-18).
    /// </summary>
    private static Dictionary<string, string> GpuOptions =>
        OperatingSystem.IsWindows() ? new() { ["dawnBackendType"] = "Vulkan" } : [];

    private InferenceSession Open(string path, OrtEpDevice? gpu)
    {
        using var so = new SessionOptions
        {
            IntraOpNumThreads = _threads,
            InterOpNumThreads = 1,
            LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR,
        };
        if (gpu is not null) so.AppendExecutionProvider(OrtEnv.Instance(), [gpu], GpuOptions);
        return new InferenceSession(path, so);
    }

    public Transcription Transcribe(float[] audio, string language, string mode, CancellationToken ct = default)
    {
        if (_status != "ready") throw new InvalidOperationException($"모델이 준비되지 않았습니다 ({_status}).");
        _lock.Wait(ct);
        try
        {
            // 기다리는 사이 다른 모델로 바꿨으면 세션이 닫혔다
            if (_disposed) throw new InvalidOperationException("모델을 바꾸는 중입니다.");
            var sw = Stopwatch.StartNew();
            var text = Run(audio, language, mode, ct);
            return new Transcription(text, sw.Elapsed.TotalSeconds);
        }
        finally
        {
            _lock.Release();
        }
    }

    private string Run(float[] audio, string language, string mode, CancellationToken ct)
    {
        var texts = new List<string>();
        foreach (var (start, end) in Chunks(audio))
        {
            ct.ThrowIfCancellationRequested();
            var t = TranscribeChunk(audio.AsSpan(start, end - start), language, mode, ct);
            if (t.Length > 0) texts.Add(t);
        }
        return string.Join(" ", texts);
    }

    /// <summary>
    /// transformers CohereAsrFeatureExtractor의 분할과 같다: 30초(35 − 5) 이하면 한 조각, 넘으면 35초마다
    /// 끝 5초 안의 0.1초 창 중 RMS가 가장 작은 곳에서 자른다.
    /// </summary>
    internal static IEnumerable<(int Start, int End)> Chunks(float[] audio)
    {
        int n = audio.Length;
        if (n <= MaxChunk - BoundarySearch)
        {
            yield return (0, n);
            yield break;
        }
        int idx = 0;
        while (idx < n)
        {
            if (idx + MaxChunk >= n)
            {
                yield return (idx, n);
                yield break;
            }
            int s0 = idx + MaxChunk - BoundarySearch, s1 = idx + MaxChunk;
            int split;
            if (s1 - s0 <= EnergyWindow) split = (s0 + s1) / 2;
            else
            {
                split = s0;
                double best = double.MaxValue;
                for (int o = 0; o < s1 - s0 - EnergyWindow; o += EnergyWindow)
                {
                    double e = 0;
                    for (int i = s0 + o; i < s0 + o + EnergyWindow; i++) e += audio[i] * (double)audio[i];
                    if (e < best)
                    {
                        best = e;
                        split = s0 + o;
                    }
                }
            }
            split = Math.Max(idx + 1, Math.Min(split, n));
            yield return (idx, split);
            idx = split;
        }
    }

    private string TranscribeChunk(ReadOnlySpan<float> audio, string language, string mode, CancellationToken ct)
    {
        var (feats, frames) = _frontend.Compute(audio);
        using var featValue = OrtValue.CreateTensorValueFromMemory(feats, [1, frames, Frontend.Bins]);
        using var encOut = _enc!.Run(_runOptions, ["input_features"], [featValue], ["last_hidden_state"]);
        var hiddenInfo = encOut[0].GetTensorTypeAndShape();
        float[] hidden;
        if (hiddenInfo.ElementDataType == TensorElementType.Float16)
        {
            var half = encOut[0].GetTensorDataAsSpan<Float16>();
            hidden = new float[half.Length];
            for (int i = 0; i < half.Length; i++) hidden[i] = (float)half[i];
        }
        else hidden = encOut[0].GetTensorDataAsSpan<float>().ToArray();
        using var hiddenValue = OrtValue.CreateTensorValueFromMemory(hidden, hiddenInfo.Shape);

        var inputNames = new List<string> { "input_ids", "encoder_hidden_states" };
        inputNames.AddRange(_pastNames);
        var empty = _pastShapes.Select(s => OrtValue.CreateTensorValueFromMemory(Array.Empty<float>(), s)).ToArray();
        IDisposableReadOnlyCollection<OrtValue>? prev = null;
        var prompt = _tok!.Prompt(language, mode);
        var generated = new List<int>();
        try
        {
            long[] ids = prompt;
            while (prompt.Length + generated.Count < MaxLength)
            {
                ct.ThrowIfCancellationRequested();
                using var idsValue = OrtValue.CreateTensorValueFromMemory(ids, [1, ids.Length]);
                var inputs = new List<OrtValue> { idsValue, hiddenValue };
                // 첫 호출은 빈 캐시: 이때 cross-attention 캐시도 만든다
                inputs.AddRange(prev is null ? empty : _pastIndex.Select(i => prev[i]));
                var outs = _dec!.Run(_runOptions, inputNames, inputs, _decOutputNames);
                prev?.Dispose();
                prev = outs;
                var logits = outs[0].GetTensorDataAsSpan<float>();
                int vocab = (int)outs[0].GetTensorTypeAndShape().Shape[2];
                var last = logits[^vocab..];
                int next = 0;
                for (int i = 1; i < last.Length; i++)
                    if (last[i] > last[next]) next = i;
                if (next == _tok.Eos) break;
                generated.Add(next);
                ids = [next];
            }
        }
        finally
        {
            prev?.Dispose();
            foreach (var v in empty) v.Dispose();
        }
        return _tok.Decode(generated);
    }

    /// <summary>받던 것을 멈추고, 돌던 받아쓰기가 끝나면 세션을 닫는다 (모델을 바꿀 때 메모리를 돌려준다).</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _status = "disposed";
        _loadCts.Cancel();
        _lock.Wait();
        try
        {
            DisposeSessions();
        }
        finally
        {
            _lock.Release();
        }
    }

    private void DisposeSessions()
    {
        var (enc, dec) = (_enc, _dec);
        (_enc, _dec) = (null, null);
        enc?.Dispose();
        dec?.Dispose();
    }

    public EngineHealth Health() =>
        new(_status, _modelName ?? _model, _device, _dtype, _loadS is { } s ? Math.Round(s, 1) : null, _error,
            _store.Progress is { } p ? new DownloadProgress(p.Done, p.Total) : null);
}
