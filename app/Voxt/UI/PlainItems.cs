using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Voxt.UI;

/// <summary>
/// 패널에 자식을 직접 넣던 자리를 바인딩으로 채울 때 쓰는 ItemsControl.
/// 스크린리더에 "목록"으로 보이지 않고 Tab으로 서지도 않아, 패널에 바로 넣던 때와 같게 보인다.
/// </summary>
internal sealed class PlainItems : ItemsControl
{
    public PlainItems() => Focusable = false;

    protected override AutomationPeer? OnCreateAutomationPeer() => null;
}
