using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Voxt.Audio;

internal sealed class RecorderException(string message, Exception? inner = null) : Exception(message, inner);

internal sealed record RecordedAudio(float[] Samples, int SampleRate)
{
    public double DurationSeconds => SampleRate == 0 ? 0 : (double)Samples.Length / SampleRate;
}

/// <summary>
/// 설정한 마이크(없으면 Windows 기본 입력 장치)를 녹음할 때마다 새로 연다 (WASAPI 공유 모드).
/// 캡처 형식 그대로 mono float로 모으고, 16kHz 변환은 녹음이 끝난 뒤에 한다.
/// </summary>
/// <param name="keepSamples">false면 음량만 알리고 소리는 모으지 않는다 (설정 창의 마이크 테스트).</param>
internal sealed class AudioRecorder(bool keepSamples = true) : IDisposable
{
    private const int LevelIntervalMs = 50;

    private readonly Lock _gate = new();
    private readonly List<float> _scratch = [];
    private MMDevice? _device;
    private WasapiRecorder? _capture;
    private List<float> _samples = [];
    private int _sampleRate;
    private TaskCompletionSource? _stopped;
    private volatile bool _stopping; // 캡처 스레드에서 읽는다
    private float _levelPeak;
    private long _lastLevelAt;

    /// <summary>음량 0~1. 캡처 스레드에서 약 20Hz로 불린다.</summary>
    public event Action<float>? Level;

    /// <summary>녹음 중 장치가 분리되는 등 예기치 않게 멈췄을 때. 캡처 스레드에서 불린다.</summary>
    public event Action<string>? Failed;

    public bool IsRecording { get; private set; }

    public string? DeviceName { get; private set; }

    /// <summary>설정한 마이크를 찾지 못해 Windows 기본 장치로 녹음 중인지.</summary>
    public bool FellBackToDefault { get; private set; }

    /// <param name="microphone">null이거나 ID가 없으면 Windows 기본 장치.</param>
    public void Start(MicrophoneSettings? microphone = null)
    {
        if (IsRecording) throw new InvalidOperationException("이미 녹음 중입니다.");
        try
        {
            _device = AudioDevices.Open(microphone, out bool fellBack);
            FellBackToDefault = fellBack;
            DeviceName = _device.FriendlyName;
            _capture = new WasapiRecorderBuilder().WithDevice(_device).WithSharedMode().WithEventSync().WithBufferLength(100).Build();
            var format = _capture.WaveFormat;
            lock (_gate)
            {
                _samples = keepSamples ? new List<float>(format.SampleRate * 30) : [];
                _sampleRate = format.SampleRate;
                _levelPeak = 0;
                _lastLevelAt = Environment.TickCount64;
            }
            _stopping = false;
            _stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _capture.DataAvailable += OnData;
            _capture.RecordingStopped += OnStopped;
            _capture.StartRecording();
            IsRecording = true;
        }
        catch (RecorderException)
        {
            Cleanup();
            throw;
        }
        catch (Exception ex)
        {
            Cleanup();
            throw new RecorderException(Describe(ex), ex);
        }
    }

    private void OnData(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)
    {
        var capture = _capture;
        if (capture is null || buffer.IsEmpty) return;
        float peak = 0;
        lock (_gate)
        {
            var target = keepSamples ? _samples : _scratch;
            if (!keepSamples) _scratch.Clear();
            int before = target.Count;
            var format = capture.WaveFormat;
            if ((flags & AudioClientBufferFlags.Silent) != 0)
                target.AddRange(new float[buffer.Length / format.BlockAlign]); // 무음 표시된 버퍼의 내용은 쓰레기일 수 있다
            else
                AudioConvert.AppendMono(buffer, format, target);
            for (int i = before; i < target.Count; i++)
                peak = Math.Max(peak, Math.Abs(target[i]));
            _levelPeak = Math.Max(_levelPeak, peak);
            long now = Environment.TickCount64;
            if (now - _lastLevelAt < LevelIntervalMs) return;
            peak = _levelPeak;
            _levelPeak = 0;
            _lastLevelAt = now;
        }
        // -60dB → 0, 0dB → 1
        float db = 20 * MathF.Log10(Math.Max(peak, 1e-6f));
        Level?.Invoke(Math.Clamp((db + 60) / 60, 0, 1));
    }

    private void OnStopped(object? sender, StoppedEventArgs e)
    {
        bool unexpected = !_stopping;
        _stopped?.TrySetResult();
        if (unexpected)
        {
            IsRecording = false;
            var message = e.Exception is null ? "마이크 녹음이 멈췄습니다." : Describe(e.Exception);
            Failed?.Invoke(message);
        }
    }

    /// <summary>녹음을 끝내고 모은 소리를 돌려준다.</summary>
    public async Task<RecordedAudio> StopAsync()
    {
        if (_capture is null) throw new InvalidOperationException("녹음 중이 아닙니다.");
        _stopping = true;
        try
        {
            _capture.StopRecording();
            if (_stopped is not null) await _stopped.Task.WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (TimeoutException)
        {
            Log.Warn("녹음 종료 대기 시간 초과");
        }
        finally
        {
            IsRecording = false;
            Cleanup();
        }
        lock (_gate)
        {
            var result = new RecordedAudio([.. _samples], _sampleRate);
            _samples = [];
            return result;
        }
    }

    /// <summary>녹음을 버린다.</summary>
    public void Cancel()
    {
        if (_capture is null) return;
        _stopping = true;
        try
        {
            _capture.StopRecording();
        }
        catch (Exception ex)
        {
            Log.Warn($"녹음 취소 중 오류: {ex.Message}");
        }
        IsRecording = false;
        Cleanup();
        lock (_gate) _samples = [];
    }

    private void Cleanup()
    {
        if (_capture is not null)
        {
            _capture.DataAvailable -= OnData;
            _capture.RecordingStopped -= OnStopped;
            try { _capture.Dispose(); } catch (Exception ex) { Log.Warn($"캡처 해제 오류: {ex.Message}"); }
            _capture = null;
        }
        _device?.Dispose();
        _device = null;
    }

    private static string Describe(Exception ex)
    {
        int hr = ex is COMException com ? com.HResult : ex.HResult;
        return unchecked((uint)hr) switch
        {
            0x80070005 => "마이크 접근이 거부됐습니다. Windows 설정 > 개인 정보 및 보안 > 마이크에서 데스크톱 앱의 마이크 접근을 허용하세요.",
            0x80070490 => "마이크를 찾을 수 없습니다.",
            0x88890004 => "마이크 연결이 끊겼습니다.",       // AUDCLNT_E_DEVICE_INVALIDATED
            0x8889000A => "다른 앱이 마이크를 독점하고 있습니다.", // AUDCLNT_E_DEVICE_IN_USE
            _ => $"마이크를 열 수 없습니다: {ex.Message}",
        };
    }

    public void Dispose() => Cancel();
}
