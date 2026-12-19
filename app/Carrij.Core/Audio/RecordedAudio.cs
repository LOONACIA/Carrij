namespace Carrij.Audio;

public sealed class RecorderException(string message, Exception? inner = null) : Exception(message, inner);

public sealed record RecordedAudio(float[] Samples, int SampleRate)
{
    public double DurationSeconds => SampleRate == 0 ? 0 : (double)Samples.Length / SampleRate;
}
