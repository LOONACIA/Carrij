namespace Carrij.Audio;

public sealed record AudioDevice(string Id, string Name);

public static class AudioDeviceResolver
{
    /// <summary>
    /// 설정한 장치가 <paramref name="active"/> 중 어느 장치로 열리는지. 녹음기가 장치를 여는 것(Windows: <c>AudioDevices.Open</c>)과 같은 규칙(ID, 없으면 같은 이름)이다.
    /// 기본 장치로 대신 녹음하게 되거나 기본 장치를 골랐으면 null.
    /// </summary>
    public static AudioDevice? Resolve(MicrophoneSettings? choice, IReadOnlyList<AudioDevice> active)
    {
        if (choice is not { Id: { Length: > 0 } id }) return null;
        return active.FirstOrDefault(d => d.Id == id)
            ?? (choice.Name is { Length: > 0 } name ? active.FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.Ordinal)) : null);
    }
}
