using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Carrij.Ui.Controls;

/// <summary>
/// − 값 + 로 숫자를 한 눈금(<see cref="RangeBase.SmallChange"/>)씩 바꾸는 컨트롤. 설정 창에서 슬라이더 대신 쓴다.
/// 눈금 사이 값(설정 파일에 직접 적은 값)에서 누르면 그쪽 방향의 가장 가까운 눈금으로 간다.
/// 표시할 글자(<see cref="Text"/>)는 단위와 함께 쓰는 쪽이 정한다. 모양은 PaperStyles.axaml의 스타일이 정한다.
/// </summary>
public sealed class Stepper : RangeBase
{
    public static readonly StyledProperty<string> TextProperty =
        AvaloniaProperty.Register<Stepper, string>(nameof(Text), "");

    static Stepper()
    {
        FocusableProperty.OverrideDefaultValue<Stepper>(true);
        ValueProperty.OverrideMetadata<Stepper>(new StyledPropertyMetadata<double>(defaultBindingMode: Avalonia.Data.BindingMode.TwoWay));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty)
            ControlAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, change.OldValue, change.NewValue);
        if (change.Property == ValueProperty || change.Property == MinimumProperty || change.Property == MaximumProperty)
            UpdateButtons();
    }

    private Button? _decrease;
    private Button? _increase;

    public string Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>스크린리더: 범위 값과 함께 단위 붙은 글자("300ms")를 값으로 읽게 한다.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new StepperAutomationPeer(this);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        if (_decrease is not null) _decrease.Click -= OnDecrease;
        if (_increase is not null) _increase.Click -= OnIncrease;
        base.OnApplyTemplate(e);
        _decrease = e.NameScope.Find<Button>("PART_Decrease");
        _increase = e.NameScope.Find<Button>("PART_Increase");
        if (_decrease is not null) _decrease.Click += OnDecrease;
        if (_increase is not null) _increase.Click += OnIncrease;
        UpdateButtons();
    }

    private void OnDecrease(object? sender, RoutedEventArgs e) => Step(-1);

    private void OnIncrease(object? sender, RoutedEventArgs e) => Step(+1);

    /// <summary>다음 눈금(+1) 또는 이전 눈금(-1)으로.</summary>
    public void Step(int direction)
    {
        double step = SmallChange > 0 ? SmallChange : 1;
        double ticks = Value / step;
        double next = direction > 0 ? Math.Floor(ticks + 1e-9) + 1 : Math.Ceiling(ticks - 1e-9) - 1;
        SetCurrentValue(ValueProperty, Math.Clamp(Math.Round(next * step, 6), Minimum, Maximum));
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
                SetCurrentValue(ValueProperty, Minimum);
                break;
            case Key.End:
                SetCurrentValue(ValueProperty, Maximum);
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

    bool IValueProvider.IsReadOnly => true;

    string IValueProvider.Value => ((Stepper)Owner).Text;

    void IValueProvider.SetValue(string? value) => throw new InvalidOperationException(UiText.Current.RangeOnly);
}
