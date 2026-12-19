using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace Carrij.Ui.Controls;

// 상태를 처음 채울 때는 움직이지 않고, 사용자가 누른 경우에만 빨간 체크를 그리거나 지운다.
internal static class SwitchMotion
{
    public static void Register() => Button.ClickEvent.AddClassHandler<CheckBox>((box, args) =>
    {
        if (!box.Classes.Contains("Switch")) return;
        var parts = box.GetVisualDescendants();
        if (parts.OfType<Shape>().FirstOrDefault(x => x.Name == "Check") is not { } check ||
            parts.OfType<Border>().FirstOrDefault(x => x.Name == "Box") is not { } square) return;

        bool on = box.IsChecked == true;
        var stroke = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(on ? 260 : 140),
            Easing = new QuadraticEaseOut(),
            Children = { Stroke(0, on ? 11 : 0), Stroke(1, on ? 0 : 11) }
        };
        var pop = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(220),
            Easing = new BackEaseOut(),
            Children = { Scale(0, on ? 0.84 : 0.90), Scale(1, 1) }
        };
        _ = stroke.RunAsync(check);
        _ = pop.RunAsync(square);
    });

    private static KeyFrame Stroke(double cue, double offset) => new()
    {
        Cue = new Cue(cue),
        Setters = { new Setter(Shape.StrokeDashOffsetProperty, offset), new Setter(Shape.OpacityProperty, 1d) }
    };

    private static KeyFrame Scale(double cue, double scale) => new()
    {
        Cue = new Cue(cue),
        Setters = { new Setter(ScaleTransform.ScaleXProperty, scale), new Setter(ScaleTransform.ScaleYProperty, scale) }
    };
}
