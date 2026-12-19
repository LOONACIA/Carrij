using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Carrij.Ui.Controls;

public sealed class SettingExpander : SettingCard
{
    public static readonly StyledProperty<bool> IsExpandedProperty =
        AvaloniaProperty.Register<SettingExpander, bool>(nameof(IsExpanded), defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<bool> IsExpandableProperty =
        AvaloniaProperty.Register<SettingExpander, bool>(nameof(IsExpandable), true);
    public static readonly StyledProperty<object?> RowsProperty =
        AvaloniaProperty.Register<SettingExpander, object?>(nameof(Rows));

    public bool IsExpanded { get => GetValue(IsExpandedProperty); set => SetValue(IsExpandedProperty, value); }
    public bool IsExpandable { get => GetValue(IsExpandableProperty); set => SetValue(IsExpandableProperty, value); }
    public object? Rows { get => GetValue(RowsProperty); set => SetValue(RowsProperty, value); }
    public event Action<bool>? ExpandedChanged;

    private Border? _header;
    private ExpandButton? _toggle;

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _header = e.NameScope.Find<Border>("PART_Header");
        _toggle = e.NameScope.Find<ExpandButton>("PART_Toggle");
        UpdateName();
    }

    private void UpdateName()
    {
        if (_toggle != null) AutomationProperties.SetName(_toggle, UiText.Current.Expand(Header));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == HeaderProperty) UpdateName();
        if (change.Property == IsExpandableProperty && !IsExpandable) SetCurrentValue(IsExpandedProperty, false);
        if (change.Property == IsExpandedProperty) ExpandedChanged?.Invoke(IsExpanded);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!IsExpandable || e.Handled || e.InitialPressMouseButton != MouseButton.Left || e.Source is not Visual source) return;
        bool Within(Visual? parent) => parent != null && (parent == source || parent.IsVisualAncestorOf(source));
        if (!Within(_header) || Within(Content as Visual) || Within(_toggle)) return;
        SetCurrentValue(IsExpandedProperty, !IsExpanded);
        e.Handled = true;
    }
}

// 펼침을 켬/끔 대신 ExpandCollapse 패턴으로 노출한다.
public sealed class ExpandButton : ToggleButton
{
    protected override AutomationPeer OnCreateAutomationPeer() => new ExpandPeer(this);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsCheckedProperty)
            ControlAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(
                ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, State(change.OldValue), State(IsChecked));
    }

    private static ExpandCollapseState State(object? value) =>
        value is true ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

    private sealed class ExpandPeer(ExpandButton button) : ButtonAutomationPeer(button), IExpandCollapseProvider
    {
        public bool ShowsMenu => false;
        public ExpandCollapseState ExpandCollapseState => State(button.IsChecked);
        public void Expand() => button.SetCurrentValue(IsCheckedProperty, true);
        public void Collapse() => button.SetCurrentValue(IsCheckedProperty, false);
    }
}
