using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls.Primitives;
using Carrij.Presentation;

namespace Carrij.Ui.Controls;

public sealed class HintLine : TemplatedControl
{
    public static readonly StyledProperty<Hint> HintProperty =
        AvaloniaProperty.Register<HintLine, Hint>(nameof(Hint), Hint.Empty);

    public Hint Hint { get => GetValue(HintProperty); set => SetValue(HintProperty, value); }

    public HintLine() => Draw(Hint.Empty);

    protected override AutomationPeer OnCreateAutomationPeer() => new HintPeer(this);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == HintProperty) Draw(Hint);
    }

    private void Draw(Hint? hint)
    {
        hint ??= Hint.Empty;
        IsVisible = hint.Text.Length != 0;
        Classes.Set("Warning", hint.Tone == HintTone.Warning);
        Classes.Set("Error", hint.Tone == HintTone.Error);
        bool announce = IsVisible && hint.Announce;
        AutomationProperties.SetLiveSetting(this, announce ? AutomationLiveSetting.Polite : AutomationLiveSetting.Off);
        var previous = AutomationProperties.GetName(this);
        AutomationProperties.SetName(this, hint.AccessibleName);
        if (announce)
            ControlAutomationPeer.CreatePeerForElement(this)?.RaisePropertyChangedEvent(
                AutomationElementIdentifiers.NameProperty, previous == hint.AccessibleName ? "" : previous, hint.AccessibleName);
    }

    private sealed class HintPeer(HintLine owner) : ControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        protected override IReadOnlyList<AutomationPeer> GetChildrenCore() => [];
    }
}
