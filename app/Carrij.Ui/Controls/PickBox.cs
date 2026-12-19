using Avalonia.Controls;
using Avalonia.Input;

namespace Carrij.Ui.Controls;

/// <summary>
/// 설정 창의 고르기 칸. 목록이 닫혀 있으면 휠로 고른 것을 바꾸지 않고 창 스크롤로 넘긴다.
/// Avalonia ComboBox는 포커스가 있으면 닫힌 채로도 휠로 다음·이전 항목을 고르고 휠을 삼켜,
/// 한 번 고른 뒤 설정 창을 스크롤하다 마이크가 모르게 바뀌었다. 펼친 목록 안의 휠은 그대로.
/// </summary>
public sealed class PickBox : ComboBox
{
    protected override Type StyleKeyOverride => typeof(ComboBox);

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (IsDropDownOpen) base.OnPointerWheelChanged(e);
    }
}
