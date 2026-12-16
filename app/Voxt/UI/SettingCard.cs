using System.Windows;
using System.Windows.Controls;

namespace Voxt.UI;

/// <summary>
/// 설정 창의 한 줄: 왼쪽에 아이콘·제목·설명, 오른쪽에 컨트롤(<see cref="ContentControl.Content"/>).
/// 모양은 SettingsWindow.xaml의 스타일이 정한다 (카드, 또는 세부 조정 안의 줄).
/// </summary>
internal sealed class SettingCard : ContentControl
{
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(string), typeof(SettingCard), new PropertyMetadata(""));

    public static readonly DependencyProperty HeaderProperty =
        DependencyProperty.Register(nameof(Header), typeof(string), typeof(SettingCard), new PropertyMetadata(""));

    public static readonly DependencyProperty DescriptionProperty =
        DependencyProperty.Register(nameof(Description), typeof(string), typeof(SettingCard), new PropertyMetadata(""));

    /// <summary>Segoe Fluent Icons 글리프.</summary>
    public string Icon
    {
        get => (string)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public string Header
    {
        get => (string)GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    /// <summary>제목 아래 설명. 비우면 자리를 차지하지 않는다.</summary>
    public string Description
    {
        get => (string)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }
}
