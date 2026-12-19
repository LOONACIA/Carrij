using Carrij.Audio;

namespace Carrij;

/// <summary>마이크 입력을 녹음하고 입력 레벨과 녹음 오류를 알린다.</summary>
public interface IAudioRecorder : IDisposable
{
    /// <summary>음량 0~1. 캡처 스레드에서 약 20Hz로 불린다.</summary>
    event Action<float>? Level;

    /// <summary>녹음 중 장치가 분리되는 등 예기치 않게 멈췄을 때. 캡처 스레드에서 불린다.</summary>
    event Action<string>? Failed;

    bool IsRecording { get; }

    string? DeviceName { get; }

    /// <summary>설정한 마이크를 찾지 못해 Windows 기본 장치로 녹음 중인지.</summary>
    bool FellBackToDefault { get; }

    /// <param name="microphone">null이거나 ID가 없으면 Windows 기본 장치.</param>
    void Start(MicrophoneSettings? microphone = null);
    Task<RecordedAudio> StopAsync();
    void Cancel();
}
