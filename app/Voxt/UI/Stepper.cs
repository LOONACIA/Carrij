using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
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
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(Stepper), new PropertyMetadata("", OnTextChanged));

    /// <summary>표시 글자가 바뀌면 스크린리더에 새 값을 알린다.</summary>
    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        UIElementAutomationPeer.FromElement((Stepper)d)?.RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, e.OldValue, e.NewValue);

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

    /// <summary>스크린리더: 범위 값과 함께 단위 붙은 글자("300ms")를 값으로 읽게 한다.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new StepperAutomationPeer(this);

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

/// <summary>
/// <see cref="Stepper"/>의 UI 자동화: 숫자 범위(위·아래 화살표로 바꾸는 값)와, 단위가 붙은 표시 글자를 값으로 보여 준다.
/// </summary>
internal sealed class StepperAutomationPeer(Stepper owner) : RangeBaseAutomationPeer(owner), IValueProvider
{
    protected override string GetClassNameCore() => nameof(Stepper);

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Spinner;

    public override object GetPattern(PatternInterface patternInterface) =>
        patternInterface == PatternInterface.Value ? this : base.GetPattern(patternInterface);

    bool IValueProvider.IsReadOnly => true;

    string IValueProvider.Value => ((Stepper)Owner).Text;

    void IValueProvider.SetValue(string value) => throw new InvalidOperationException("값은 범위로만 바꿀 수 있습니다.");
}
