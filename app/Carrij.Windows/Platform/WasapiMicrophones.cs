using Carrij.Audio;

namespace Carrij.Platform;

internal sealed class WasapiMicrophones : IMicrophones
{
    public IReadOnlyList<AudioDevice> ListCapture() => AudioDevices.ListCapture();
    public AudioDevice? GetDefaultCapture() => AudioDevices.GetDefaultCapture();
}
