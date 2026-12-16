using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Voxt.UI;

/// <summary>
/// − 값 + 로 숫자를 한 눈금(<see cref="RangeBase.SmallChange"/>)씩 바꾸는 컨트롤. 설정 창에서 슬라이더 대신 쓴다.
/// 눈금 사이 값(설정 파일에 직접 적은 값)에서 누르면 그쪽 방향의 가장 가까운 눈금으로 간다.
/// 표시할 글자(<see cref="Text"/>)는 단위와 함께 쓰는 쪽이 정한다. 모양은 SettingsWindow.xaml의 스타일이 정한다.
/// </summary>
internal sealed class Stepper : RangeBase
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(Stepper), new PropertyMetadata(""));

    private ButtonBase? _decrease;
    private ButtonBase? _increase;

    static Stepper()
    {
        FocusableProperty.OverrideMetadata(typeof(Stepper), new FrameworkPropertyMetadata(true));
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public override void OnApplyTemplate()
    {
        if (_decrease is not null) _decrease.Click -= OnDecrease;
        if (_increase is not null) _increase.Click -= OnIncrease;
        base.OnApplyTemplate();
        _decrease = GetTemplateChild("PART_Decrease") as ButtonBase;
        _increase = GetTemplateChild("PART_Increase") as ButtonBase;
        if (_decrease is not null) _decrease.Click += OnDecrease;
        if (_increase is not null) _increase.Click += OnIncrease;
        UpdateButtons();
    }

    private void OnDecrease(object sender, RoutedEventArgs e) => Step(-1);

    private void OnIncrease(object sender, RoutedEventArgs e) => Step(+1);

    /// <summary>다음 눈금(+1) 또는 이전 눈금(-1)으로.</summary>
    public void Step(int direction)
    {
        double step = SmallChange > 0 ? SmallChange : 1;
        double ticks = Value / step;
        double next = direction > 0 ? Math.Floor(ticks + 1e-9) + 1 : Math.Ceiling(ticks - 1e-9) - 1;
        Value = Math.Clamp(Math.Round(next * step, 6), Minimum, Maximum);
    }

    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        UpdateButtons();
    }

    protected override void OnMinimumChanged(double oldMinimum, double newMinimum)
    {
        base.OnMinimumChanged(oldMinimum, newMinimum);
        UpdateButtons();
    }

    protected override void OnMaximumChanged(double oldMaximum, double newMaximum)
    {
        base.OnMaximumChanged(oldMaximum, newMaximum);
        UpdateButtons();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Up or Key.Right:
                Step(+1);
                break;
            case Key.Down or Key.Left:
                Step(-1);
                break;
            case Key.Home:
                Value = Minimum;
                break;
            case Key.End:
                Value = Maximum;
                break;
            default:
                base.OnKeyDown(e);
                return;
        }
        e.Handled = true;
    }

    private void UpdateButtons()
    {
        if (_decrease is not null) _decrease.IsEnabled = Value > Minimum;
        if (_increase is not null) _increase.IsEnabled = Value < Maximum;
    }
}
