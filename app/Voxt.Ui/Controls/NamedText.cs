using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace Voxt.Ui.Controls;

/// <summary>
/// 스크린리더가 글자 대신 정해 준 이름(<see cref="AutomationProperties.NameProperty"/>)을 읽는 글.
/// Avalonia의 TextBlock은 이름을 정해도 글자를 읽는다 (WPF는 이름을 읽었다). 예: 모델 칸의 "연결 전"을 "모델: 연결 전"으로.
/// </summary>
public class NamedText : TextBlock
{
    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(NamedText owner) : TextBlockAutomationPeer(owner)
    {
        protected override string? GetNameCore() =>
            AutomationProperties.GetName(Owner) is { Length: > 0 } name ? name : base.GetNameCore();
    }
}
