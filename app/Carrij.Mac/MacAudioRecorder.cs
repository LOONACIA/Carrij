using System.Runtime.InteropServices;
using Carrij.Audio;
using static Carrij.Mac.MacNative;

namespace Carrij.Mac;

public sealed class MacAudioRecorderFactory : IAudioRecorderFactory
{
    public IAudioRecorder Create(bool keepSamples) => new MacAudioRecorder(keepSamples);
}

public sealed unsafe partial class MacAudioRecorder(bool keepSamples = true) : IAudioRecorder
{
    private const string Audio = "/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox";
    private static string Denied => UiText.Current.MacDenied;
    private static string Missing => UiText.Current.MissingMic;
    private readonly Lock _gate = new();
    // StopAsync가 시간 초과로 돌아간 뒤에도 큐 해제가 끝날 때까지 추적한다.
    private readonly HashSet<Session> _sessions = [];
    private Session? _active;
    private bool _disposed;
    public event Action<float>? Level;
    public event Action<string>? Failed;
    public bool IsRecording { get { lock (_gate) return _active != null; } }
    public string? DeviceName { get; private set; }
    public bool FellBackToDefault { get; private set; }

    public void Start(MicrophoneSettings? microphone = null)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_active != null) throw new InvalidOperationException(UiText.Current.AlreadyRecording);
            DeviceName = null;
            FellBackToDefault = false;
            try { StartCapture(microphone); }
            catch (Exception ex) when (ex is not RecorderException)
            {
                throw new RecorderException(UiText.Current.MacMicError(ex.Message), ex);
            }
        }
    }

    private void StartCapture(MicrophoneSettings? microphone)
    {
        var microphones = new MacMicrophones();
        var inputs = microphones.ListCapture();
        var selected = AudioDeviceResolver.Resolve(microphone, inputs);
        var device = selected ?? (inputs.Count > 0 ? microphones.GetDefaultCapture() : null);
        if (device == null) throw new RecorderException(Missing);
        switch (MacMicrophonePermission.Status())
        {
            case 0:
                // 처음 녹음할 때 macOS에 묻는다. 허용 창이 떠 있는 동안 이번 녹음은 시작하지 않는다
                _ = MacMicrophonePermission.RequestAsync();
                throw new RecorderException(UiText.Current.MicPrompt);
            case 3: break;
            default: throw new RecorderException(Denied);
        }

        var session = new Session(this, device.Id, keepSamples);
        session.Thread.Start();
        // 시작 결과는 녹음 스레드가 _gate를 잡기 전에 알린다.
        session.Started.Task.GetAwaiter().GetResult();
        _sessions.Add(session);
        _active = session;
        DeviceName = device.Name;
        FellBackToDefault = selected == null && !string.IsNullOrEmpty(microphone?.Id);
    }

    private void Notify(Session session, float level, string? error)
    {
        Action<float>? onLevel = null;
        Action<string>? onFailed = null;
        lock (_gate)
        {
            if (_active != session) return;
            if (error == null) onLevel = Level;
            else
            {
                _active = null;
                onFailed = Failed;
            }
        }
        onLevel?.Invoke(level);
        if (error != null) onFailed?.Invoke(error);
    }

    private Session? Detach(bool keep = false)
    {
        lock (_gate)
        {
            var session = _active;
            _active = null;
            if (session != null)
            {
                session.ReturnSamples = keep;
                session.Stopping = true;
            }
            return session;
        }
    }

    public Task<RecordedAudio> StopAsync()
    {
        var session = Detach(keep: true) ?? throw new InvalidOperationException(UiText.Current.NotRecording);
        return session.Result.Task.WaitAsync(TimeSpan.FromSeconds(2));
    }

    public void Cancel() => Detach()?.Join();
    public void Dispose()
    {
        Session[] sessions;
        lock (_gate)
        {
            _disposed = true;
            Detach();
            sessions = [.. _sessions];
        }
        foreach (var session in sessions) session.Join();
    }

    // 큐 생성·콜백·해제를 같은 run loop에 묶는다. 재시작해도 이전 큐가 새 녹음에 접근하지 않는다.
    private sealed class Session
    {
        private readonly MacAudioRecorder _owner;
        private readonly string _uid;
        private readonly Samples _audio;
        private int _rate;
        private long _lastData;
        private string? _error;
        internal readonly Thread Thread;
        internal readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal volatile bool Stopping;
        internal bool ReturnSamples;
        internal readonly TaskCompletionSource<RecordedAudio> Result = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal Session(MacAudioRecorder owner, string uid, bool keep)
        {
            _owner = owner;
            _uid = uid;
            _audio = new Samples(keep);
            Thread = new Thread(Run) { IsBackground = true, Name = "carrij-audio" };
        }

        internal void Join()
        {
            if (Thread != Thread.CurrentThread) Thread.Join();
        }

        private void Run()
        {
            try
            {
                Record();
                if (_error != null) throw new RecorderException(_error);
                if (ReturnSamples) Result.SetResult(_audio.Finish(_rate));
                else Result.TrySetCanceled();
            }
            catch (Exception ex)
            {
                var error = ex as RecorderException ?? new RecorderException(ex.Message, ex);
                if (Started.TrySetException(error)) return;
                if (Stopping && ReturnSamples) Result.TrySetException(error);
                else Result.TrySetCanceled();
                _owner.Notify(this, 0, error.Message);
            }
            finally
            {
                lock (_owner._gate) _owner._sessions.Remove(this);
            }
        }

        private void Record()
        {
            using var pool = new Pool();
            InputCallback callback = Input;
            nint queue = 0;
            try
            {
                _rate = MacMicrophones.SampleRate(_uid);
                if (_rate <= 0) throw new RecorderException(Missing);
                // AudioQueue가 장치 입력을 캡처 속도의 mono Float32로 변환한다.
                Format format = new() { Rate = _rate };
                Check(AudioQueueNewInput(in format, Marshal.GetFunctionPointerForDelegate(callback), 0,
                    CFRunLoopGetCurrent(), DefaultMode, 0, out queue));
                var uid = String(_uid);
                Check(AudioQueueSetProperty(queue, 0x61716364, &uid, (uint)sizeof(nint))); // aqcd
                for (int i = 0; i < 12; i++)
                {
                    Check(AudioQueueAllocateBuffer(queue, (uint)(_rate / 100 * sizeof(float)), out var buffer));
                    Check(AudioQueueEnqueueBuffer(queue, buffer, 0, 0));
                }
                Check(AudioQueueStart(queue, 0));
                Started.SetResult();
                _lastData = _audio.LastLevel = Environment.TickCount64;
                while (!Stopping && _error == null)
                {
                    CFRunLoopRunInMode(DefaultMode, 0.05, 1);
                    if (!Stopping && Environment.TickCount64 - _lastData > 2000)
                        _error = new MacMicrophones().ListCapture().Any(d => d.Id == _uid)
                            ? UiText.Current.MicStopped : UiText.Current.MicDisconnected;
                }
            }
            finally
            {
                if (queue != 0)
                {
                    AudioQueueStop(queue, 1);
                    int status = AudioQueueDispose(queue, 1);
                    if (status != 0) Log.Warn($"녹음 큐 해제 오류: {status}");
                }
                GC.KeepAlive(callback);
            }
        }

        private void Input(nint context, nint queue, Buffer* buffer, nint timestamp, uint packets, nint descriptions)
        {
            if (Stopping || _error != null) return;
            try
            {
                var data = new ReadOnlySpan<float>(buffer->Data, checked((int)buffer->Size) / sizeof(float));
                if (!data.IsEmpty)
                {
                    _lastData = Environment.TickCount64;
                    if (_audio.Append(data, _lastData) is float level) _owner.Notify(this, level, null);
                }
                if (!Stopping) Check(AudioQueueEnqueueBuffer(queue, buffer, 0, 0));
            }
            catch (Exception ex) { _error = ex.Message; }
        }

        private static void Check(int status)
        {
            if (status == -66676) throw new RecorderException(Denied);
            if (status != 0) throw new RecorderException(UiText.Current.AudioQueueError(status));
        }
    }

    internal sealed class Samples(bool keep)
    {
        private readonly List<float>? _samples = keep ? [] : null;
        private float _peak;
        internal long LastLevel { get; set; }

        internal float? Append(ReadOnlySpan<float> data, long now)
        {
            _samples?.AddRange(data);
            foreach (var sample in data) _peak = Math.Max(_peak, Math.Abs(sample));
            if (now - LastLevel < 50) return null;
            float db = 20 * MathF.Log10(Math.Max(_peak, 1e-6f));
            _peak = 0;
            LastLevel = now;
            return Math.Clamp((db + 60) / 60, 0, 1);
        }

        internal RecordedAudio Finish(int rate) => new(_samples?.ToArray() ?? [], rate);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Format()
    {
        public double Rate;
        public uint Id = 0x6C70636D, Flags = 9; // lpcm, Float | Packed
        public uint BytesPerPacket = 4, FramesPerPacket = 1, BytesPerFrame = 4, Channels = 1, Bits = 32, Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Buffer
    {
        public uint Capacity;
        public float* Data;
        public uint Size;
    }

    private delegate void InputCallback(nint context, nint queue, Buffer* buffer, nint timestamp, uint packets, nint descriptions);
    [LibraryImport(Audio)] private static partial int AudioQueueNewInput(in Format format, nint callback, nint context, nint loop, nint mode, uint flags, out nint queue);
    [LibraryImport(Audio)] private static partial int AudioQueueSetProperty(nint queue, uint property, void* value, uint size);
    [LibraryImport(Audio)] private static partial int AudioQueueAllocateBuffer(nint queue, uint size, out Buffer* buffer);
    [LibraryImport(Audio)] private static partial int AudioQueueEnqueueBuffer(nint queue, Buffer* buffer, uint count, nint descriptions);
    [LibraryImport(Audio)] private static partial int AudioQueueStart(nint queue, nint start);
    [LibraryImport(Audio)] private static partial int AudioQueueStop(nint queue, byte immediate);
    [LibraryImport(Audio)] private static partial int AudioQueueDispose(nint queue, byte immediate);
}
