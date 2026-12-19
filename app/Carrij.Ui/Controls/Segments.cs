using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Carrij.Ui.Controls;

public sealed class Segments : AvaloniaObject
{
    public static readonly AttachedProperty<string?> ValueProperty =
        AvaloniaProperty.RegisterAttached<Segments, Panel, string?>("Value", "\0", defaultBindingMode: BindingMode.TwoWay);

    public static string? GetValue(Panel panel) => panel.GetValue(ValueProperty);
    public static void SetValue(Panel panel, string? value) => panel.SetValue(ValueProperty, value);

    // 처음 값이 들어올 때 한 번만 이벤트를 단다 (값을 지웠다 다시 넣어도 두 번 달지 않게)
    private static readonly AttachedProperty<bool> IsWiredProperty =
        AvaloniaProperty.RegisterAttached<Segments, Panel, bool>("IsWired");

    static Segments() => ValueProperty.Changed.AddClassHandler<Panel>((panel, change) =>
    {
        if (!panel.GetValue(IsWiredProperty))
        {
            panel.SetValue(IsWiredProperty, true);
            panel.Loaded += (_, _) => Refresh(panel);
            panel.AddHandler(ToggleButton.IsCheckedChangedEvent, Checked);
            panel.AddHandler(InputElement.KeyDownEvent, Navigate, RoutingStrategies.Tunnel);
        }
        Refresh(panel);
    });

    private static void Checked(object? sender, RoutedEventArgs e)
    {
        if (sender is Panel panel && e.Source is RadioButton { IsChecked: true, Tag: string tag }
            && !string.Equals(tag, GetValue(panel), StringComparison.OrdinalIgnoreCase))
            panel.SetCurrentValue(ValueProperty, tag);
    }

    private static void Refresh(Panel panel)
    {
        var choices = panel.Children.OfType<RadioButton>().ToList();
        var selected = choices.FirstOrDefault(c => c.Tag is string tag &&
            string.Equals(tag, GetValue(panel), StringComparison.OrdinalIgnoreCase));
        var stop = selected ?? choices.FirstOrDefault();
        foreach (var button in choices)
        {
            button.IsChecked = button == selected;
            button.IsTabStop = button == stop;
        }
    }

    private static void Navigate(object? sender, KeyEventArgs e)
    {
        int direction = e.Key switch { Key.Right or Key.Down => 1, Key.Left or Key.Up => -1, _ => 0 };
        if (direction == 0 || sender is not Panel panel || e.Source is not RadioButton current) return;
        e.Handled = true;
        var choices = panel.Children.OfType<RadioButton>().ToList();
        for (int i = 1; i < choices.Count; i++)
        {
            var next = choices[(choices.IndexOf(current) + direction * i + choices.Count) % choices.Count];
            if (!next.IsEffectivelyEnabled || !next.IsEffectivelyVisible) continue;
            next.IsChecked = true;
            next.Focus(NavigationMethod.Directional);
            return;
        }
    }
}
