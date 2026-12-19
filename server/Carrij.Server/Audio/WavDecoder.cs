using System.Buffers.Binary;
using System.Text;

namespace Carrij.Server.Audio;

internal sealed class AudioDecodeException(ServerText text) : Exception(text.Korean)
{
    public ServerText Text { get; } = text;
}

/// <summary>
/// 업로드된 WAV를 16kHz mono float32로 바꾼다. 디스크를 쓰지 않는다.
/// PCM 8·16·24·32비트와 float32·float64를 받고, 다채널은 평균으로 mono를 만들며, 16kHz가 아니면 다시 표본화한다.
/// </summary>
internal static class WavDecoder
{
    public const int SampleRate = 16_000;
    /// <summary>받는 오디오의 최대 길이. 앱의 녹음은 최대 5분이고, 요청 크기 제한(16MB)으로는 16kHz PCM16 약 8분이다.</summary>
    public const int MaxSeconds = 10 * 60;

    public static float[] Decode(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
            throw new AudioDecodeException(new(
                "오디오가 비어 있습니다.",
                "The audio is empty."));
        if (data.Length < 12 || !data[..4].SequenceEqual("RIFF"u8) || !data.Slice(8, 4).SequenceEqual("WAVE"u8))
            throw new AudioDecodeException(new(
                "오디오를 읽을 수 없습니다: WAV(RIFF) 형식만 받습니다.",
                "Only WAV (RIFF) audio is supported."));

        int format = 0, channels = 0, rate = 0, bits = 0;
        ReadOnlySpan<byte> samples = default;
        bool haveFmt = false, haveData = false;
        int pos = 12;
        while (pos + 8 <= data.Length)
        {
            var id = Encoding.ASCII.GetString(data.Slice(pos, 4));
            long size = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(pos + 4, 4));
            int body = pos + 8;
            // 녹음을 끝내기 전에 헤더를 쓴 파일은 data 크기가 0이나 0xFFFFFFFF일 수 있다: 남은 바이트를 모두 쓴다
            long avail = data.Length - body;
            if (id == "data" && (size == 0 || size > avail)) size = avail;
            if (size > avail)
                throw new AudioDecodeException(new(
                    "오디오를 읽을 수 없습니다: WAV가 잘렸습니다.",
                    "The WAV file is incomplete."));
            var chunk = data.Slice(body, (int)size);
            if (id == "fmt ")
            {
                if (chunk.Length < 16)
                    throw new AudioDecodeException(new(
                        "오디오를 읽을 수 없습니다: fmt 청크가 짧습니다.",
                        "The WAV fmt chunk is too short."));
                format = BinaryPrimitives.ReadUInt16LittleEndian(chunk);
                channels = BinaryPrimitives.ReadUInt16LittleEndian(chunk[2..]);
                rate = BinaryPrimitives.ReadInt32LittleEndian(chunk[4..]);
                bits = BinaryPrimitives.ReadUInt16LittleEndian(chunk[14..]);
                if (format == 0xFFFE && chunk.Length >= 26) format = BinaryPrimitives.ReadUInt16LittleEndian(chunk[24..]); // WAVE_FORMAT_EXTENSIBLE
                haveFmt = true;
            }
            else if (id == "data")
            {
                samples = chunk;
                haveData = true;
            }
            pos = body + (int)size + (int)(size & 1);
        }
        if (!haveFmt || !haveData)
            throw new AudioDecodeException(new(
                "오디오를 읽을 수 없습니다: fmt 또는 data 청크가 없습니다.",
                "The WAV file is missing the fmt or data chunk."));
        if (channels < 1 || rate < 1000 || rate > 384_000)
            throw new AudioDecodeException(new(
                $"오디오를 읽을 수 없습니다: 채널 {channels}, {rate}Hz.",
                $"Can't read audio with {channels} channels at {rate} Hz."));
        bool pcm = format == 1 && bits is 8 or 16 or 24 or 32;
        bool flt = format == 3 && bits is 32 or 64;
        if (!pcm && !flt)
            throw new AudioDecodeException(new(
                $"지원하지 않는 WAV 형식입니다 (형식 {format}, {bits}비트).",
                $"Unsupported WAV format (format {format}, {bits} bits)."));

        int width = bits / 8;
        int frames = samples.Length / (width * channels);
        // 크기 제한은 바이트라서, 표본화율이 낮으면 작은 파일도 몇 시간짜리가 된다 (다시 표본화와 추론이 그만큼 걸리고 다른 기기를 막음)
        if (frames / (double)rate > MaxSeconds)
            throw new AudioDecodeException(new(
                $"오디오가 너무 깁니다 ({frames / (double)rate / 60:0.0}분, 최대 {MaxSeconds / 60}분).",
                $"Audio is too long ({frames / (double)rate / 60:0.0} min, maximum {MaxSeconds / 60} min)."));
        var mono = new float[frames];
        for (int f = 0; f < frames; f++)
        {
            double sum = 0;
            for (int c = 0; c < channels; c++)
                sum += Sample(samples.Slice((f * channels + c) * width, width), format, bits);
            mono[f] = (float)(sum / channels);
        }
        return rate == SampleRate ? mono : Resample(mono, rate, SampleRate);
    }

    private static double Sample(ReadOnlySpan<byte> b, int format, int bits) => (format, bits) switch
    {
        (1, 8) => (b[0] - 128) / 128.0,
        (1, 16) => BinaryPrimitives.ReadInt16LittleEndian(b) / 32768.0,
        (1, 24) => ((b[0] | (b[1] << 8) | (b[2] << 16)) << 8 >> 8) / 8388608.0,
        (1, 32) => BinaryPrimitives.ReadInt32LittleEndian(b) / 2147483648.0,
        (3, 32) => BinaryPrimitives.ReadSingleLittleEndian(b),
        _ => BinaryPrimitives.ReadDoubleLittleEndian(b),
    };

    /// <summary>Hann 창을 씌운 sinc 보간. 내릴 때는 차단 주파수를 낮춰 겹침(aliasing)을 막는다.</summary>
    internal static float[] Resample(float[] x, int from, int to)
    {
        const int halfWidth = 16; // 입력 표본 기준 한쪽 탭 수 (내릴 때는 비율만큼 넓어진다)
        double ratio = (double)to / from;
        double cutoff = Math.Min(1.0, ratio) * 0.97;
        int n = (int)Math.Floor(x.Length * ratio);
        var y = new float[n];
        double width = halfWidth / Math.Min(1.0, ratio);
        for (int i = 0; i < n; i++)
        {
            double t = i / ratio;
            int lo = (int)Math.Ceiling(t - width), hi = (int)Math.Floor(t + width);
            double sum = 0, norm = 0;
            for (int k = Math.Max(lo, 0); k <= Math.Min(hi, x.Length - 1); k++)
            {
                double d = k - t;
                double arg = Math.PI * d * cutoff;
                double sinc = Math.Abs(arg) < 1e-9 ? 1 : Math.Sin(arg) / arg;
                double w = 0.5 + 0.5 * Math.Cos(Math.PI * d / (width + 1));
                double h = sinc * w;
                sum += x[k] * h;
                norm += h;
            }
            y[i] = norm == 0 ? 0 : (float)(sum / norm);
        }
        return y;
    }
}
