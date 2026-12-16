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
