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

    // null을 돌려주면 WPF가 ItemsControl 기본 peer(목록과, 항목 ToString을 이름으로 단 DataItem)를 대신 만든다.
    // 그래서 자기는 컨트롤로 드러나지 않고 화면 속 자식(글자·단추)만 내보이는 peer를 준다.
    protected override AutomationPeer OnCreateAutomationPeer() => new TransparentPeer(this);

    private sealed class TransparentPeer(PlainItems owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override bool IsControlElementCore() => false;
        protected override bool IsContentElementCore() => false;
    }
}
