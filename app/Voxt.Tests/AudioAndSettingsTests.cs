using System.Buffers.Binary;
using NAudio.Wave;
using Voxt.Audio;

namespace Voxt.Tests;

public class AudioConvertTests
{
    [Fact]
    public void Float_stereo_is_averaged_to_mono()
    {
        var format = WaveFormat.CreateIeeeFloatWaveFormat(48_000, 2);
        var bytes = new byte[16];
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(0), 0.5f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(4), -0.1f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(8), 1f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(12), 0f);
        var dest = new List<float>();
        AudioConvert.AppendMono(bytes, format, dest);
        Assert.Equal(2, dest.Count);
        Assert.Equal(0.2f, dest[0], 5);
        Assert.Equal(0.5f, dest[1], 5);
    }

    [Fact]
    public void Pcm16_and_pcm24_are_scaled()
    {
        var dest = new List<float>();
        var pcm16 = new byte[4];
        BinaryPrimitives.WriteInt16LittleEndian(pcm16.AsSpan(0), short.MinValue);
        BinaryPrimitives.WriteInt16LittleEndian(pcm16.AsSpan(2), 16384);
        AudioConvert.AppendMono(pcm16, new WaveFormat(44_100, 16, 1), dest);
        Assert.Equal(-1f, dest[0], 4);
        Assert.Equal(0.5f, dest[1], 4);

        dest.Clear();
        byte[] pcm24 = [0x00, 0x00, 0xC0, 0xFF, 0xFF, 0x3F]; // -0.5, 약 +0.5
        AudioConvert.AppendMono(pcm24, new WaveFormat(48_000, 24, 1), dest);
        Assert.Equal(-0.5f, dest[0], 4);
        Assert.Equal(0.5f, dest[1], 3);
    }

    [Fact]
    public void Extensible_float_format_is_supported()
    {
        var format = new WaveFormatExtensible(48_000, 32, 2);
        Assert.Equal(WaveFormatEncoding.Extensible, format.Encoding);
        var dest = new List<float>();
        // WaveFormatExtensible(…, 32, …)는 float 하위 형식
        var bytes = new byte[8];
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(0), 0.25f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(4), 0.75f);
        AudioConvert.AppendMono(bytes, format, dest);
        Assert.Equal(0.5f, Assert.Single(dest), 5);
    }

    [Fact]
    public void Wav_is_16k_mono_pcm16_with_consistent_header()
    {
        const int rate = 48_000;
        var samples = new float[rate * 2];
        for (int i = 0; i < samples.Length; i++) samples[i] = 0.3f * MathF.Sin(2 * MathF.PI * 440 * i / rate);

        var wav = AudioConvert.ToWav16kMono(samples, rate);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(wav, 8, 4));
        Assert.Equal(wav.Length - 8, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(4)));
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(20)));       // PCM
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(22)));       // mono
        Assert.Equal(16_000, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24)));
        Assert.Equal(16, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(34)));
        int dataBytes = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(40));
        Assert.Equal(wav.Length - 44, dataBytes);
        Assert.InRange(dataBytes / 2, 32_000 - 200, 32_000 + 200); // 2초 × 16kHz

        // NAudio로 다시 읽어 소리가 살아 있는지
        using var reader = new WaveFileReader(new MemoryStream(wav));
        Assert.Equal(16_000, reader.WaveFormat.SampleRate);
        var peak = 0f;
        var sampleProvider = reader.ToSampleProvider();
        var buf = new float[4096];
        int n;
        while ((n = sampleProvider.Read(buf)) > 0)
            for (int i = 0; i < n; i++) peak = Math.Max(peak, Math.Abs(buf[i]));
        Assert.InRange(peak, 0.25f, 0.35f);
    }

    [Fact]
    public void Five_minutes_fit_in_server_limit()
    {
        var wav = AudioConvert.ToWav16kMono(new float[16_000 * 300], 16_000);
        Assert.True(wav.Length < 16 * 1024 * 1024);
    }
}

public class SettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "voxt-tests-" + Guid.NewGuid().ToString("N"));

    private string SettingsPath => Path.Combine(_dir, "settings.json");

    [Fact]
    public void Missing_file_is_created_with_defaults()
    {
        var s = SettingsStore.Load(SettingsPath, out var error);
        Assert.Null(error);
        Assert.True(File.Exists(SettingsPath));
        Assert.Equal(["Ctrl", "Win"], s.Hotkey);
        var json = File.ReadAllText(SettingsPath);
        Assert.Contains("\"holdThresholdMs\": 300", json);
        Assert.Contains("\"restoreDelayMs\": 500", json);
    }

    [Fact]
    public void Partial_file_keeps_other_defaults_and_allows_comments()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, """
            {
              // 노트북
              "server": { "model": "nano", "device": "cpu" },
              "transcriptMode": "verbatim",
            }
            """);
        var s = SettingsStore.Load(SettingsPath, out var error);
        Assert.Null(error);
        Assert.Equal("nano", s.Server.Model);
        Assert.Equal("cpu", s.Server.Device);
        Assert.Equal("verbatim", s.TranscriptMode);
        Assert.Equal(300, s.HoldThresholdMs);
        Assert.True(s.Paste.RestoreClipboard);
    }

    [Fact]
    public void Broken_file_falls_back_without_overwriting()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, "{ not json");
        var s = SettingsStore.Load(SettingsPath, out var error);
        Assert.NotNull(error);
        Assert.Equal(["Ctrl", "Win"], s.Hotkey);
        Assert.Equal("{ not json", File.ReadAllText(SettingsPath));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }
}

public class MicrophoneResolveTests
{
    private static readonly AudioDevice[] Active = [new("id-a", "USB Mic"), new("id-b", "Headset")];

    [Fact]
    public void Default_microphone_resolves_to_null()
    {
        Assert.Null(AudioDevices.Resolve(new MicrophoneSettings(), Active));
    }

    [Fact]
    public void Same_id_is_found()
    {
        Assert.Equal("id-b", AudioDevices.Resolve(new MicrophoneSettings { Id = "id-b", Name = "Headset" }, Active)?.Id);
    }

    [Fact]
    public void Changed_id_is_found_by_name_like_the_recorder()
    {
        // USB 포트를 바꾸면 ID만 달라진다: 녹음기는 같은 이름의 장치를 쓰므로 설정 창도 그렇게 보여야 한다
        Assert.Equal("id-a", AudioDevices.Resolve(new MicrophoneSettings { Id = "old-id", Name = "USB Mic" }, Active)?.Id);
    }

    [Fact]
    public void Missing_device_falls_back_to_default()
    {
        Assert.Null(AudioDevices.Resolve(new MicrophoneSettings { Id = "gone", Name = "Gone Mic" }, Active));
    }
}
