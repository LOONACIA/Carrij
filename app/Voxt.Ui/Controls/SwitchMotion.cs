using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace Voxt.Ui.Controls;

// 상태를 처음 채울 때는 움직이지 않고, 사용자가 누른 경우에만 스위치를 부드럽게 민다.
internal static class SwitchMotion
{
    public static void Register() => Button.ClickEvent.AddClassHandler<CheckBox>((box, args) =>
    {
        if (!box.Classes.Contains("Switch")) return;
        if (box.GetVisualDescendants().OfType<Border>().FirstOrDefault(x => x.Name == "Knob") is not { } knob) return;

        bool on = box.IsChecked == true;
        var slide = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(160),
            Easing = new CubicEaseOut(),
            Children =
            {
                Slide(0, on ? 0 : 18, 0.92),
                Slide(0.6, on ? 19 : -1, 1.04),
                Slide(1, on ? 18 : 0, 1.0),
            }
        };
        _ = slide.RunAsync(knob);
    });

    private static KeyFrame Slide(double cue, double x, double scale) => new()
    {
        Cue = new Cue(cue),
        Setters =
        {
            new Setter(TranslateTransform.XProperty, x),
            new Setter(ScaleTransform.ScaleXProperty, scale),
            new Setter(ScaleTransform.ScaleYProperty, scale),
        }
    };
}
