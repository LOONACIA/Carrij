using System.Numerics;

namespace Carrij.Server.Asr;

/// <summary>
/// log-mel 특징. transformers의 CohereAsrFeatureExtractor와 같은 계산:
/// 디더 → 프리엠퍼시스 0.97 → 양쪽 256 영 패딩 → 512 FFT(hop 160, Hann 400을 가운데에) → 파워 → 128 mel(slaney)
/// → log(x + 2^-24) → 유효 프레임으로 mel 빈마다 평균·표준편차 정규화 → 유효 범위 밖은 0.
/// </summary>
internal sealed class Frontend
{
    public const int Bins = 128;
    private const int SampleRate = 16_000, NFft = 512, Hop = 160, Win = 400;
    private const double Dither = 1e-5, Preemphasis = 0.97, LogGuard = 5.9604644775390625e-08; // 2^-24

    private readonly double[] _window = new double[NFft];
    private readonly float[][] _mel = new float[Bins][]; // 0이 아닌 구간만
    private readonly int[] _melStart = new int[Bins];

    public Frontend()
    {
        int left = (NFft - Win) / 2;
        for (int i = 0; i < Win; i++) _window[left + i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (Win - 1)); // periodic=False
        var full = MelFilters();
        for (int m = 0; m < Bins; m++)
        {
            int a = 0, b = full.GetLength(1) - 1;
            while (a < b && full[m, a] == 0) a++;
            while (b > a && full[m, b] == 0) b--;
            _melStart[m] = a;
            _mel[m] = Enumerable.Range(a, b - a + 1).Select(f => full[m, f]).ToArray();
        }
    }

    /// <summary>transformers audio_utils.mel_filter_bank(norm="slaney", mel_scale="slaney")와 같다. [mel, 주파수 빈]</summary>
    internal static float[,] MelFilters()
    {
        int freqBins = NFft / 2 + 1;
        static double HzToMel(double f) => f < 1000 ? f * 3 / 200 : 15 + Math.Log(f / 1000) * 27 / Math.Log(6.4);
        static double MelToHz(double m) => m < 15 ? m * 200 / 3 : 1000 * Math.Exp(Math.Log(6.4) / 27 * (m - 15));
        double melMin = HzToMel(0), melMax = HzToMel(SampleRate / 2.0);
        var edges = new double[Bins + 2];
        for (int i = 0; i < edges.Length; i++) edges[i] = MelToHz(melMin + (melMax - melMin) * i / (Bins + 1));
        var result = new float[Bins, freqBins];
        for (int m = 0; m < Bins; m++)
        {
            double enorm = 2.0 / (edges[m + 2] - edges[m]);
            for (int f = 0; f < freqBins; f++)
            {
                double hz = (SampleRate / 2) * (double)f / (freqBins - 1);
                double down = (hz - edges[m]) / (edges[m + 1] - edges[m]);
                double up = (edges[m + 2] - hz) / (edges[m + 2] - edges[m + 1]);
                result[m, f] = (float)(Math.Max(0, Math.Min(down, up)) * enorm);
            }
        }
        return result;
    }

    /// <summary>[frames, 128] 행 우선. 디더 난수는 표본 수로 시드를 정해 같은 입력이면 같은 결과.</summary>
    public (float[] Features, int Frames) Compute(ReadOnlySpan<float> audio)
    {
        int n = audio.Length;
        int valid = n / Hop;
        var rng = new Random(n);
        var x = new double[n];
        for (int i = 0; i < n; i++) x[i] = audio[i] + Dither * Gaussian(rng);
        for (int i = n - 1; i > 0; i--) x[i] -= Preemphasis * x[i - 1];
        int pad = NFft / 2;
        int frames = 1 + n / Hop;
        int freq = NFft / 2 + 1;
        var v = new double[frames * Bins];
        var buf = new Complex[NFft];
        var power = new double[freq];
        for (int t = 0; t < frames; t++)
        {
            for (int k = 0; k < NFft; k++)
            {
                int idx = t * Hop + k - pad;
                buf[k] = idx >= 0 && idx < n ? x[idx] * _window[k] : 0;
            }
            Fft(buf);
            for (int f = 0; f < freq; f++) power[f] = buf[f].Real * buf[f].Real + buf[f].Imaginary * buf[f].Imaginary;
            for (int m = 0; m < Bins; m++)
            {
                var w = _mel[m];
                int s0 = _melStart[m];
                double s = 0;
                for (int f = 0; f < w.Length; f++) s += power[s0 + f] * w[f];
                v[t * Bins + m] = Math.Log(s + LogGuard);
            }
        }
        var output = new float[frames * Bins];
        if (valid < 2) return (output, frames); // 정규화할 수 없을 만큼 짧다 (0.1초 미만은 서버가 모델을 돌리지 않는다)
        for (int m = 0; m < Bins; m++)
        {
            double sum = 0;
            for (int t = 0; t < valid; t++) sum += v[t * Bins + m];
            double mean = sum / valid;
            double sq = 0;
            for (int t = 0; t < valid; t++) sq += (v[t * Bins + m] - mean) * (v[t * Bins + m] - mean);
            double std = Math.Sqrt(sq / (valid - 1)) + 1e-5;
            for (int t = 0; t < valid; t++) output[t * Bins + m] = (float)((v[t * Bins + m] - mean) / std);
        }
        return (output, frames);
    }

    private static double Gaussian(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

    private static void Fft(Complex[] a)
    {
        int n = a.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) (a[i], a[j]) = (a[j], a[i]);
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            var w = Complex.FromPolarCoordinates(1, -2 * Math.PI / len);
            for (int i = 0; i < n; i += len)
            {
                Complex wn = 1;
                for (int k = 0; k < len / 2; k++)
                {
                    var u = a[i + k];
                    var t = a[i + k + len / 2] * wn;
                    a[i + k] = u + t;
                    a[i + k + len / 2] = u - t;
                    wn *= w;
                }
            }
        }
    }
}
