using Voxt.Audio;

namespace Voxt.Platform;

internal sealed class WasapiRecorderFactory : IAudioRecorderFactory
{
    public IAudioRecorder Create(bool keepSamples) => new AudioRecorder(keepSamples);
}
