using System.Buffers.Binary;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Carrij.Audio;

/// <summary>캡처 형식 → mono float, 그리고 16kHz mono PCM16 WAV 변환.</summary>
public static class AudioConvert
{
    public const int TargetSampleRate = 16_000;

    private static readonly Guid SubtypePcm = new("00000001-0000-0010-8000-00aa00389b71");
    private static readonly Guid SubtypeIeeeFloat = new("00000003-0000-0010-8000-00aa00389b71");

    private enum SampleKind { Float32, Int16, Int24, Int32 }

    /// <summary>캡처 버퍼를 채널 평균의 mono float로 바꿔 dest에 덧붙인다.</summary>
    public static void AppendMono(ReadOnlySpan<byte> data, WaveFormat format, List<float> dest)
    {
        var kind = KindOf(format);
        int channels = format.Channels;
        int bytesPerSample = format.BitsPerSample / 8;
        int frameBytes = bytesPerSample * channels;
        int frames = data.Length / frameBytes;
        for (int f = 0; f < frames; f++)
        {
            float sum = 0;
            int frameStart = f * frameBytes;
            for (int c = 0; c < channels; c++)
                sum += ReadSample(data.Slice(frameStart + c * bytesPerSample, bytesPerSample), kind);
            dest.Add(sum / channels);
        }
    }

    private static SampleKind KindOf(WaveFormat format)
    {
        bool isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat
                       || (format is WaveFormatExtensible ext && ext.SubFormat == SubtypeIeeeFloat);
        bool isPcm = format.Encoding == WaveFormatEncoding.Pcm
                     || (format is WaveFormatExtensible ext2 && ext2.SubFormat == SubtypePcm);
        return (isFloat, isPcm, format.BitsPerSample) switch
        {
            (true, _, 32) => SampleKind.Float32,
            (_, true, 16) => SampleKind.Int16,
            (_, true, 24) => SampleKind.Int24,
            (_, true, 32) => SampleKind.Int32,
            _ => throw new NotSupportedException(UiText.Current.UnsupportedFormat(format.ToString())),
        };
    }

    private static float ReadSample(ReadOnlySpan<byte> b, SampleKind kind) => kind switch
    {
        SampleKind.Float32 => BinaryPrimitives.ReadSingleLittleEndian(b),
        SampleKind.Int16 => BinaryPrimitives.ReadInt16LittleEndian(b) / 32768f,
        SampleKind.Int24 => ((b[2] << 24) | (b[1] << 16) | (b[0] << 8)) / 2147483648f,
        SampleKind.Int32 => BinaryPrimitives.ReadInt32LittleEndian(b) / 2147483648f,
        _ => 0,
    };

    public static float[] Resample(float[] input, int fromRate, int toRate)
    {
        if (fromRate == toRate || input.Length == 0) return input;
        var resampler = new WdlResamplingSampleProvider(new FloatArraySampleProvider(input, fromRate), toRate);
        var output = new List<float>((int)((long)input.Length * toRate / fromRate) + 1024);
        var buffer = new float[16_384];
        int read;
        while ((read = resampler.Read(buffer)) > 0)
            output.AddRange(buffer.AsSpan(0, read));
        return [.. output];
    }

    /// <summary>16kHz mono PCM16 WAV 바이트. 서버의 요청 크기 제한(16MB) 안에 5분이 들어간다(약 9.6MB).</summary>
    public static byte[] ToWav16kMono(float[] samples, int sampleRate)
    {
        var mono16k = Resample(samples, sampleRate, TargetSampleRate);
        int dataBytes = mono16k.Length * 2;
        var wav = new byte[44 + dataBytes];
        var span = wav.AsSpan();
        "RIFF"u8.CopyTo(span);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..], 36 + dataBytes);
        "WAVE"u8.CopyTo(span[8..]);
        "fmt "u8.CopyTo(span[12..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..], 16);            // fmt 청크 크기
        BinaryPrimitives.WriteInt16LittleEndian(span[20..], 1);             // PCM
        BinaryPrimitives.WriteInt16LittleEndian(span[22..], 1);             // mono
        BinaryPrimitives.WriteInt32LittleEndian(span[24..], TargetSampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(span[28..], TargetSampleRate * 2); // byte rate
        BinaryPrimitives.WriteInt16LittleEndian(span[32..], 2);             // block align
        BinaryPrimitives.WriteInt16LittleEndian(span[34..], 16);            // bits per sample
        "data"u8.CopyTo(span[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[40..], dataBytes);
        var pcm = span[44..];
        for (int i = 0; i < mono16k.Length; i++)
        {
            float s = Math.Clamp(mono16k[i], -1f, 1f);
            BinaryPrimitives.WriteInt16LittleEndian(pcm[(i * 2)..], (short)MathF.Round(s * 32767f));
        }
        return wav;
    }

    private sealed class FloatArraySampleProvider(float[] samples, int sampleRate) : ISampleProvider
    {
        private int _position;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1);

        public int Read(Span<float> buffer)
        {
            int count = Math.Min(buffer.Length, samples.Length - _position);
            samples.AsSpan(_position, count).CopyTo(buffer);
            _position += count;
            return count;
        }
    }
}
