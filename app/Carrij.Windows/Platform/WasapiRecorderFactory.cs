using Carrij.Audio;

namespace Carrij.Platform;

internal sealed class WasapiRecorderFactory : IAudioRecorderFactory
{
    public IAudioRecorder Create(bool keepSamples) => new AudioRecorder(keepSamples);
}
