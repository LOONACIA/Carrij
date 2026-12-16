using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Voxt.UI;

/// <summary>
/// 몇 개 중 하나를 고르는 선택지 묶음(라디오 버튼, Segment 스타일).
/// 키보드: Tab은 묶음에서 고른 것 하나에만 서고, 화살표로 옆 선택지를 고른다 (Windows 라디오 버튼과 같게).
/// </summary>
internal static class Segments
{
    private static readonly DependencyProperty IsWiredProperty = DependencyProperty.RegisterAttached(
        "IsWired", typeof(bool), typeof(Segments), new PropertyMetadata(false));

    // 첫 바인딩 값이 null이나 빈 문자열이어도 OnValueChanged가 호출되도록 한다.
    public static readonly DependencyProperty ValueProperty = DependencyProperty.RegisterAttached(
        "Value", typeof(string), typeof(Segments),
        new FrameworkPropertyMetadata("\0", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnValueChanged));

    public static string? GetValue(Panel panel) => (string?)panel.GetValue(ValueProperty);
    public static void SetValue(Panel panel, string? value) => panel.SetValue(ValueProperty, value);

    private static void OnValueChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var panel = (Panel)sender;
        if (!(bool)panel.GetValue(IsWiredProperty))
        {
            panel.SetValue(IsWiredProperty, true);
            Wire(panel, value =>
            {
                if (!string.Equals(GetValue(panel), value, StringComparison.OrdinalIgnoreCase))
                    panel.SetCurrentValue(ValueProperty, value);
            }, () => false);
        }
        Select(panel, (string?)e.NewValue ?? "");
    }

    /// <summary>사용자가 고르면 적용한다. <paramref name="quiet"/>가 true인 동안(값을 채우는 중) 고른 것은 적용하지 않는다.</summary>
    public static void Wire(Panel segments, Action<string> apply, Func<bool> quiet)
    {
        foreach (var button in segments.Children.OfType<RadioButton>())
        {
            button.Checked += (_, _) =>
            {
                UpdateTabStops(segments);
                if (!quiet() && button.Tag is string value) apply(value);
            };
        }
        segments.PreviewKeyDown += (_, e) =>
        {
            int direction = e.Key switch { Key.Right or Key.Down => +1, Key.Left or Key.Up => -1, _ => 0 };
            if (direction == 0 || e.OriginalSource is not RadioButton current) return;
            e.Handled = true;
            var choices = segments.Children.OfType<RadioButton>().ToList();
            for (int i = 1; i < choices.Count; i++)
            {
                var next = choices[((choices.IndexOf(current) + direction * i) % choices.Count + choices.Count) % choices.Count];
                if (!next.IsEnabled) continue;
                next.Focus();
                next.IsChecked = true;
                return;
            }
        };
        UpdateTabStops(segments);
    }

    /// <summary>현재 값의 선택지를 고른다. 설정 파일에만 있는 값이면 아무것도 고르지 않는다.</summary>
    public static void Select(Panel segments, string current)
    {
        foreach (var button in segments.Children.OfType<RadioButton>())
            button.IsChecked = string.Equals(button.Tag as string, current, StringComparison.OrdinalIgnoreCase);
        UpdateTabStops(segments);
    }

    /// <summary>Tab이 고른 선택지에만 서게 한다. 고른 것이 없으면 첫 선택지에.</summary>
    public static void UpdateTabStops(Panel segments)
    {
        var choices = segments.Children.OfType<RadioButton>().ToList();
        var stop = choices.FirstOrDefault(c => c.IsChecked == true) ?? choices.FirstOrDefault();
        foreach (var choice in choices) choice.IsTabStop = choice == stop;
    }
}
