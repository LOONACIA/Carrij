namespace Carrij;

public interface IAudioRecorderFactory
{
    IAudioRecorder Create(bool keepSamples);
}
