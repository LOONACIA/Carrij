using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Voxt.Audio;

namespace Voxt.Mac;

public sealed unsafe partial class MacMicrophones : IMicrophones
{
    private const string Audio = "/System/Library/Frameworks/CoreAudio.framework/CoreAudio";
    private const string Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const uint SystemObject = 1;
    private const uint Utf8 = 0x08000100;

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Address(ReadOnlySpan<byte> selector, ReadOnlySpan<byte> scope)
    {
        public readonly uint Selector = BinaryPrimitives.ReadUInt32BigEndian(selector);
        public readonly uint Scope = BinaryPrimitives.ReadUInt32BigEndian(scope);
        public readonly uint Element = 0;
    }

    private static ReadOnlySpan<uint> DeviceIds()
    {
        var devices = new Address("dev#"u8, "glob"u8);
        int status = AudioObjectGetPropertyDataSize(SystemObject, in devices, 0, 0, out uint size);
        if (status != 0 || size == 0)
        {
            if (status != 0) Log.Warn($"입력 장치 목록 크기 조회 실패 (CoreAudio {status})");
            return [];
        }
        var ids = new uint[size / sizeof(uint)];
        fixed (uint* buffer = ids)
            status = AudioObjectGetPropertyData(SystemObject, in devices, 0, 0, ref size, buffer);
        if (status != 0)
        {
            Log.Warn($"입력 장치 목록 조회 실패 (CoreAudio {status})");
            return [];
        }

        return ids.AsSpan(0, (int)(size / sizeof(uint)));
    }

    public IReadOnlyList<AudioDevice> ListCapture()
    {
        var inputs = new Address("stm#"u8, "inpt"u8);
        var result = new List<AudioDevice>();
        foreach (uint id in DeviceIds())
        {
            if (Read<uint>(id, "livn"u8) != 0 &&
                AudioObjectGetPropertyDataSize(id, in inputs, 0, 0, out uint bytes) == 0 && bytes > 0 &&
                Device(id) is { } device)
                result.Add(device);
        }
        return [.. result.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public AudioDevice? GetDefaultCapture() => Device(Read<uint>(SystemObject, "dIn "u8));

    internal static int SampleRate(string uid)
    {
        foreach (uint id in DeviceIds())
            if (Text(id, "uid "u8) == uid) return (int)Math.Round(Read<double>(id, "nsrt"u8));
        return 0;
    }

    private static AudioDevice? Device(uint id) =>
        id != 0 && Text(id, "uid "u8) is { } uid && Text(id, "lnam"u8) is { } name
            ? new AudioDevice(uid, name) : null;

    private static T Read<T>(uint id, ReadOnlySpan<byte> selector) where T : unmanaged
    {
        var address = new Address(selector, "glob"u8);
        uint size = (uint)sizeof(T);
        T value;
        return AudioObjectGetPropertyData(id, in address, 0, 0, ref size, &value) == 0 ? value : default;
    }

    private static string? Text(uint id, ReadOnlySpan<byte> selector)
    {
        nint str = Read<nint>(id, selector);
        if (str == 0) return null;
        try
        {
            var buffer = new byte[checked((int)CFStringGetLength(str) * 3 + 1)];
            fixed (byte* p = buffer)
                return CFStringGetCString(str, p, buffer.Length, Utf8) != 0 ? Marshal.PtrToStringUTF8((nint)p) : null;
        }
        finally { CFRelease(str); }
    }

    [LibraryImport(Audio)]
    private static partial int AudioObjectGetPropertyDataSize(uint id, in Address address, uint length, nint qualifier, out uint size);
    [LibraryImport(Audio)]
    private static partial int AudioObjectGetPropertyData(uint id, in Address address, uint length, nint qualifier, ref uint size, void* data);
    [LibraryImport(Foundation)]
    private static partial nint CFStringGetLength(nint str);
    [LibraryImport(Foundation)]
    private static partial byte CFStringGetCString(nint str, byte* buffer, nint size, uint encoding);
    [LibraryImport(Foundation)]
    private static partial void CFRelease(nint value);
}
