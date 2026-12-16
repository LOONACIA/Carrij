namespace Voxt;

public interface IAudioRecorderFactory
{
    IAudioRecorder Create(bool keepSamples);
}
