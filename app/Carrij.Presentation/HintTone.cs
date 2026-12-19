namespace Carrij.Presentation;

public enum HintTone { Normal, Warning, Error }

/// <summary>
/// 카드 아래 안내 줄 하나. 보일 때마다 새로 만든다: 같은 글이 다시 와도 화면이 다시 그리고
/// (<see cref="Announce"/>면) 스크린리더에 다시 알리게 (같은 단추를 또 눌렀을 때의 결과도 들리도록).
/// </summary>
public sealed class Hint(string text, HintTone tone = HintTone.Normal, bool announce = true)
{
    public static readonly Hint Empty = new("", HintTone.Normal, announce: false);

    public string Text { get; } = text;
    public HintTone Tone { get; } = tone;
    public string AccessibleName => Tone switch
    {
        HintTone.Error => UiText.Current.ErrorName(Text),
        HintTone.Warning => UiText.Current.WarningName(Text),
        _ => Text,
    };
    public bool Announce { get; } = announce;
}
