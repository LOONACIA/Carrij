using Carrij.Audio;

namespace Carrij;

/// <summary>사용할 수 있는 마이크 목록과 기본 마이크를 알려 준다.</summary>
public interface IMicrophones
{
    IReadOnlyList<AudioDevice> ListCapture();
    AudioDevice? GetDefaultCapture();
}
