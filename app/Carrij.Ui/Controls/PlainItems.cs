using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace Carrij.Ui.Controls;

public sealed class PlainItems : ItemsControl
{
    protected override Type StyleKeyOverride => typeof(ItemsControl);
    public PlainItems() => Focusable = IsTabStop = false;

    protected override AutomationPeer OnCreateAutomationPeer() => new TransparentPeer(this);

    private sealed class TransparentPeer(PlainItems owner) : ControlAutomationPeer(owner)
    {
        protected override bool IsControlElementCore() => false;
        protected override bool IsContentElementCore() => false;
    }
}
