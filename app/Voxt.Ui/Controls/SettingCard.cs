using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.LogicalTree;
using Avalonia.Media;

namespace Voxt.Ui.Controls;

public class SettingCard : ContentControl
{
    public static readonly StyledProperty<Geometry?> IconProperty =
        AvaloniaProperty.Register<SettingCard, Geometry?>(nameof(Icon));
    public static readonly StyledProperty<string> HeaderProperty =
        AvaloniaProperty.Register<SettingCard, string>(nameof(Header), "");
    public static readonly StyledProperty<string> DescriptionProperty =
        AvaloniaProperty.Register<SettingCard, string>(nameof(Description), "");

    public Geometry? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public string Header { get => GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }
    public string Description { get => GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    private readonly List<IDisposable> _labels = [];

    public SettingCard() => Loaded += (_, _) => LabelContent();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ContentProperty || change.Property == HeaderProperty || change.Property == DescriptionProperty)
            LabelContent();
    }

    private void LabelContent()
    {
        foreach (var label in _labels) label.Dispose();
        _labels.Clear();
        if (Content is not Control control) return;
        var full = string.IsNullOrEmpty(Description) ? Header : $"{Header}. {Description}";
        if (control is Panel or Border)
        {
            foreach (var choice in control.GetLogicalDescendants().OfType<RadioButton>())
                Label(choice, AutomationProperties.HelpTextProperty, full);
            return;
        }

        // 지역 값과 바인딩은 스타일보다 우선한다. 버튼 글자가 나중에 들어오면 Loaded에서 이름을 거둔다.
        bool hasText = control is ContentControl { Content: string };
        if (!hasText) Label(control, AutomationProperties.NameProperty, Header);
        Label(control, AutomationProperties.HelpTextProperty, hasText ? full : Description);
    }

    private void Label(Control control, StyledProperty<string?> property, string text)
    {
        if (control.SetValue(property, text, BindingPriority.Style) is { } label) _labels.Add(label);
    }
}
