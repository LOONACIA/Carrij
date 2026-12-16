using NAudio.CoreAudioApi;

namespace Voxt.Audio;

internal sealed record AudioDevice(string Id, string Name);

/// <summary>녹음 장치 목록과 선택한 장치 열기.</summary>
internal static class AudioDevices
{
    /// <summary>사용할 수 있는(활성) 녹음 장치. 이름순.</summary>
    public static IReadOnlyList<AudioDevice> ListCapture()
    {
        var list = new List<AudioDevice>();
        using var enumerator = new MMDeviceEnumerator();
        using var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
        for (int i = 0; i < devices.Count; i++)
        {
            using var device = devices[i];
            list.Add(new AudioDevice(device.ID, device.FriendlyName));
        }
        return [.. list.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Windows 기본 녹음 장치. 없으면 null.</summary>
    public static AudioDevice? GetDefaultCapture()
    {
        using var enumerator = new MMDeviceEnumerator();
        if (!enumerator.TryGetDefaultAudioEndpoint(DataFlow.Capture, Role.Console, out var device) || device is null) return null;
        using (device) return new AudioDevice(device.ID, device.FriendlyName);
    }

    /// <summary>
    /// 설정한 장치가 <paramref name="active"/> 중 어느 장치로 열리는지. <see cref="Open"/>과 같은 규칙(ID, 없으면 같은 이름)이다.
    /// 기본 장치로 대신 녹음하게 되거나 기본 장치를 골랐으면 null.
    /// </summary>
    public static AudioDevice? Resolve(MicrophoneSettings? choice, IReadOnlyList<AudioDevice> active)
    {
        if (choice is not { Id: { Length: > 0 } id }) return null;
        return active.FirstOrDefault(d => d.Id == id)
            ?? (choice.Name is { Length: > 0 } name ? active.FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.Ordinal)) : null);
    }

    /// <summary>
    /// 설정한 장치를 연다. ID로 못 찾으면 같은 이름의 활성 장치(USB 포트를 바꾸면 ID가 바뀔 수 있음),
    /// 그것도 없으면 Windows 기본 장치를 연다. 기본 장치로 대신 열었으면 <paramref name="fellBack"/>이 true.
    /// </summary>
    public static MMDevice Open(MicrophoneSettings? choice, out bool fellBack)
    {
        fellBack = false;
        using var enumerator = new MMDeviceEnumerator();
        if (choice is { Id: { Length: > 0 } id })
        {
            try
            {
                var device = enumerator.GetDevice(id);
                if (device.State == DeviceState.Active) return device;
                device.Dispose();
            }
            catch (Exception)
            {
                // 장치가 사라짐 → 이름으로 찾는다
            }
            if (choice.Name is { Length: > 0 } name)
            {
                using var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
                for (int i = 0; i < devices.Count; i++)
                {
                    var device = devices[i];
                    if (string.Equals(device.FriendlyName, name, StringComparison.Ordinal)) return device;
                    device.Dispose();
                }
            }
            fellBack = true;
        }
        if (!enumerator.TryGetDefaultAudioEndpoint(DataFlow.Capture, Role.Console, out var fallback) || fallback is null)
            throw new RecorderException("마이크를 찾을 수 없습니다. Windows 소리 설정에서 입력 장치를 확인하세요.");
        return fallback;
    }
}
