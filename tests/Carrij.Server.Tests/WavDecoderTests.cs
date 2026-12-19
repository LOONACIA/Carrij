using System.Net;
using Carrij.Server.Advertise;
using Carrij.Server.Audio;

namespace Carrij.Server.Tests;

/// <summary>업로드 WAV 해석과 16kHz 변환. 틀리면 모델이 조용히 엉뚱한 소리를 받는다.</summary>
public sealed class WavDecoderTests
{
    private static byte[] Wav(int format, int bits, int rate, int channels, Func<int, int, double> sample, int frames, bool extraChunk = false)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        int width = bits / 8, data = frames * channels * width;
        w.Write("RIFF"u8);
        w.Write(0);
        w.Write("WAVE"u8);
        if (extraChunk)
        {
            w.Write("LIST"u8);
            w.Write(3);
            w.Write(new byte[4]); // 홀수 크기 + 채움 바이트
        }
        w.Write("fmt "u8);
        w.Write(40);
        w.Write((short)-2); // WAVE_FORMAT_EXTENSIBLE
        w.Write((short)channels);
        w.Write(rate);
        w.Write(rate * channels * width);
        w.Write((short)(channels * width));
        w.Write((short)bits);
        w.Write((short)22);
        w.Write((short)bits);
        w.Write(0);
        w.Write((short)format);
        w.Write(new byte[14]);
        w.Write("data"u8);
        w.Write(data);
        for (int f = 0; f < frames; f++)
            for (int c = 0; c < channels; c++)
            {
                double v = sample(f, c);
                switch (format, bits)
                {
                    case (1, 8): w.Write((byte)Math.Round(v * 127 + 128)); break;
                    case (1, 16): w.Write((short)Math.Round(v * 32767)); break;
                    case (1, 24):
                        int x = (int)Math.Round(v * 8388607);
                        w.Write((byte)x);
                        w.Write((byte)(x >> 8));
                        w.Write((byte)(x >> 16));
                        break;
                    case (3, 32): w.Write((float)v); break;
                }
            }
        return ms.ToArray();
    }

    private static double Rms(float[] x, int skip = 200) =>
        Math.Sqrt(x.Skip(skip).Take(x.Length - 2 * skip).Average(v => (double)v * v));

    [Theory]
    [InlineData(1, 8)]
    [InlineData(1, 16)]
    [InlineData(1, 24)]
    [InlineData(3, 32)]
    public void Every_sample_format_decodes_to_the_same_mono_signal(int format, int bits)
    {
        // 왼쪽 0.5, 오른쪽 -0.1 → 평균 0.2
        var audio = WavDecoder.Decode(Wav(format, bits, 16_000, 2, (_, c) => c == 0 ? 0.5 : -0.1, 1000, extraChunk: true));
        Assert.Equal(1000, audio.Length);
        Assert.All(audio, v => Assert.Equal(0.2, v, 0.01));
    }

    [Fact]
    public void Resampling_keeps_speech_band_tones_and_removes_what_16k_cannot_hold()
    {
        double Tone(int rate, double hz, int frames) =>
            Rms(WavDecoder.Decode(Wav(1, 16, rate, 1, (f, _) => 0.5 * Math.Sin(2 * Math.PI * hz * f / rate), frames)));

        double full = 0.5 / Math.Sqrt(2);
        Assert.Equal(full, Tone(48_000, 1000, 48_000), 0.02);
        Assert.Equal(full, Tone(44_100, 3000, 44_100), 0.02);
        Assert.Equal(full, Tone(8_000, 500, 8_000), 0.02);
        // 12kHz는 16kHz 표본화로 담을 수 없다: 4kHz로 접혀 들어오지(aliasing) 않고 사라져야 한다
        Assert.True(Tone(48_000, 12_000, 48_000) < full * 0.05);
        Assert.InRange(WavDecoder.Decode(Wav(1, 16, 44_100, 1, (_, _) => 0, 44_100)).Length, 15_999, 16_001);
    }

    [Fact]
    public void Non_wav_and_truncated_input_is_rejected()
    {
        Assert.Throws<AudioDecodeException>(() => WavDecoder.Decode([]));
        Assert.Throws<AudioDecodeException>(() => WavDecoder.Decode("not a wav file at all"u8));
        var wav = Wav(1, 16, 16_000, 1, (_, _) => 0, 100);
        Assert.Throws<AudioDecodeException>(() => WavDecoder.Decode(wav.AsSpan(0, 30)));
    }

    [Fact]
    public void Advertised_addresses_prefer_private_lan_over_vpn()
    {
        static string[] Pick(params string[] ips) => Advertiser.PickAddresses(ips.Select(IPAddress.Parse)).Select(a => a.ToString()).ToArray();
        Assert.Equal(["192.168.0.10"], Pick("127.0.0.1", "100.64.0.5", "192.168.0.10"));
        Assert.Equal(["10.0.0.2", "172.20.1.1"], Pick("10.0.0.2", "172.20.1.1", "10.0.0.2"));
        Assert.Equal(["100.64.0.5"], Pick("127.0.0.1", "169.254.1.1", "100.64.0.5"));
        Assert.Empty(Pick("127.0.0.1", "::1"));
    }
}
