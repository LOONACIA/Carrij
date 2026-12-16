using System.Runtime.ExceptionServices;
using Voxt.UI;

namespace Voxt.Tests;

public class StepperTests
{
    /// <summary>WPF 컨트롤은 STA 스레드에서만 만들 수 있다.</summary>
    private static void OnSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    [Theory]
    [InlineData(300, +1, 350)]
    [InlineData(300, -1, 250)]
    [InlineData(320, +1, 350)] // 설정 파일에 적은 눈금 사이 값 → 그 방향의 가장 가까운 눈금
    [InlineData(320, -1, 300)]
    [InlineData(800, +1, 800)] // 끝에서 멈춘다
    [InlineData(150, -1, 150)]
    public void StepsToNeighbouringTick(double value, int direction, double expected) => OnSta(() =>
    {
        var stepper = new Stepper { Minimum = 150, Maximum = 800, SmallChange = 50, Value = value };
        stepper.Step(direction);
        Assert.Equal(expected, stepper.Value);
    });

    [Fact]
    public void DecimalStepsHaveNoFloatingPointDrift() => OnSta(() =>
    {
        var stepper = new Stepper { Minimum = 0.2, Maximum = 2, SmallChange = 0.1, Value = 0.2 };
        for (int i = 0; i < 5; i++) stepper.Step(+1);
        Assert.Equal(0.7, stepper.Value); // 0.7000000000000001이 아니라
        stepper.Step(-1);
        Assert.Equal(0.6, stepper.Value);
    });
}

public class SettingsAccessibilityTests
{
    private static void OnSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    [Fact]
    public void Stepper_reads_its_unit_text_as_value() => OnSta(() =>
    {
        var stepper = new Stepper { Minimum = 150, Maximum = 800, SmallChange = 50, Value = 300, Text = "300ms" };
        var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(stepper);
        Assert.Equal(System.Windows.Automation.Peers.AutomationControlType.Spinner, peer.GetAutomationControlType());
        var value = Assert.IsAssignableFrom<System.Windows.Automation.Provider.IValueProvider>(
            peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Value));
        Assert.Equal("300ms", value.Value);
        var range = Assert.IsAssignableFrom<System.Windows.Automation.Provider.IRangeValueProvider>(
            peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.RangeValue));
        Assert.Equal(300, range.Value);
    });

    [Fact]
    public void Textless_control_is_named_after_the_card() => OnSta(() =>
    {
        var box = new System.Windows.Controls.CheckBox();
        var card = new SettingCard { Header = "바로 붙여넣기", Description = "끄면 클립보드에만", Content = box };
        Assert.Equal("바로 붙여넣기", System.Windows.Automation.AutomationProperties.GetName(box));
        Assert.Equal("끄면 클립보드에만", System.Windows.Automation.AutomationProperties.GetHelpText(box));
        card.Header = "다른 제목"; // 카드가 붙인 이름은 제목을 따라간다
        Assert.Equal("다른 제목", System.Windows.Automation.AutomationProperties.GetName(box));
    });

    [Fact]
    public void Text_button_keeps_its_text_and_gets_the_card_as_help() => OnSta(() =>
    {
        var button = new System.Windows.Controls.Button { Content = "바꾸기" };
        _ = new SettingCard { Header = "음성 인식 서버", Description = "이 PC에서 실행합니다", Content = button };
        Assert.Equal("", System.Windows.Automation.AutomationProperties.GetName(button));
        Assert.Equal("음성 인식 서버. 이 PC에서 실행합니다", System.Windows.Automation.AutomationProperties.GetHelpText(button));
    });

    [Fact]
    public void Given_name_is_not_overwritten() => OnSta(() =>
    {
        var box = new System.Windows.Controls.CheckBox();
        System.Windows.Automation.AutomationProperties.SetName(box, "직접 정한 이름");
        _ = new SettingCard { Header = "제목", Content = box };
        Assert.Equal("직접 정한 이름", System.Windows.Automation.AutomationProperties.GetName(box));
    });

    [Fact]
    public void Expander_reports_changes_and_collapses_when_nothing_to_expand() => OnSta(() =>
    {
        var expander = new SettingExpander { Header = "음성 인식 서버" };
        var seen = new List<bool>();
        expander.ExpandedChanged += seen.Add;
        expander.IsExpanded = true;
        expander.IsExpandable = false; // 펼칠 것이 없어지면 접힌다
        Assert.False(expander.IsExpanded);
        Assert.Equal([true, false], seen);
    });

    [Fact]
    public void Expander_rows_are_logical_children() => OnSta(() =>
    {
        var rows = new System.Windows.Controls.StackPanel();
        var expander = new SettingExpander { Content = new System.Windows.Controls.ComboBox(), Rows = rows };
        Assert.Same(expander, System.Windows.LogicalTreeHelper.GetParent(rows));
        Assert.Equal(2, System.Windows.LogicalTreeHelper.GetChildren(expander).Cast<object>().Count());
    });
}
