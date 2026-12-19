using Carrij.Audio;

namespace Carrij.Tests;

public class MicrophoneResolveTests
{
    private static readonly AudioDevice[] Active = [new("id-a", "USB Mic"), new("id-b", "Headset")];

    /// <summary>
    /// 저장한 마이크 → 쓸 장치: ID가 같으면 그것, ID가 바뀌었으면(USB 포트를 바꾼 경우) 같은 이름, 둘 다 없으면 기본(null).
    /// 녹음기와 설정 창이 같은 규칙을 써야 설정 창이 실제로 녹음하는 장치를 보여 준다.
    /// </summary>
    [Theory]
    [InlineData(null, null, null)]
    [InlineData("id-b", "Headset", "id-b")]
    [InlineData("old-id", "USB Mic", "id-a")]
    [InlineData("gone", "Gone Mic", null)]
    public void Saved_microphone_resolves_by_id_then_name(string? id, string? name, string? expected) =>
        Assert.Equal(expected, AudioDeviceResolver.Resolve(new MicrophoneSettings { Id = id, Name = name }, Active)?.Id);
}
