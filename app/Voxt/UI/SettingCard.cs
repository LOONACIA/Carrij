using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Voxt.UI;

/// <summary>
/// 설정 창의 한 줄: 왼쪽에 아이콘·제목·설명, 오른쪽에 컨트롤(<see cref="ContentControl.Content"/>).
/// 모양은 SettingsWindow.xaml의 스타일이 정한다 (카드, 또는 세부 조정 안의 줄).
/// 오른쪽 컨트롤에는 스크린리더가 읽을 이름(제목)과 도움말(설명)을 붙인다: 켬/끔 칸·숫자 조정은 글자가 없어 이름이 비고,
/// "바꾸기"·"연결" 같은 버튼은 무엇을 바꾸는지 알 수 없으므로.
/// </summary>
internal class SettingCard : ContentControl
{
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(string), typeof(SettingCard), new PropertyMetadata(""));

    public static readonly DependencyProperty HeaderProperty =
        DependencyProperty.Register(nameof(Header), typeof(string), typeof(SettingCard), new PropertyMetadata("", OnLabelChanged));

    public static readonly DependencyProperty DescriptionProperty =
        DependencyProperty.Register(nameof(Description), typeof(string), typeof(SettingCard), new PropertyMetadata("", OnLabelChanged));

    public SettingCard()
    {
        // XAML은 내용을 먼저 붙이고 그 안의 선택지를 나중에 채우므로, 다 만들어진 뒤에 한 번 더
        Loaded += (_, _) => LabelContent();
    }

    private static void OnLabelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((SettingCard)d).LabelContent();

    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        LabelContent();
    }

    /// <summary>
    /// 글자 없는 컨트롤(켬/끔 칸, 숫자 조정)은 제목을 이름으로, 글자 있는 버튼은 글자를 이름으로 두고 제목을 도움말로.
    /// 선택지 묶음(패널 안의 라디오 버튼)은 각 선택지의 도움말에 제목을 둔다. 컨트롤에 이름을 직접 정했으면 이름은 건드리지 않는다.
    /// </summary>
    private void LabelContent()
    {
        if (Content is Control control)
        {
            bool hasText = control is ContentControl { Content: string };
            var current = AutomationProperties.GetName(control);
            bool ours = string.IsNullOrEmpty(current) || current == _givenName;
            // 글자가 나중에 들어온 버튼(XAML은 버튼을 카드에 먼저 붙인다)은 앞서 붙인 이름을 거둔다
            // 템플릿의 이름 바인딩은 아직 값이 없어도 그대로 둔다.
            if (ours && !System.Windows.Data.BindingOperations.IsDataBound(control, AutomationProperties.NameProperty))
                AutomationProperties.SetName(control, _givenName = hasText ? "" : Header);
            AutomationProperties.SetHelpText(control, hasText ? Join(Header, Description) : Description);
        }
        else if (Content is DependencyObject panel)
        {
            foreach (var choice in Descendants(panel).OfType<RadioButton>())
                AutomationProperties.SetHelpText(choice, Join(Header, Description));
        }
    }

    private static string Join(string header, string description) =>
        string.IsNullOrEmpty(description) ? header : $"{header}. {description}";

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var grandchild in Descendants(child)) yield return grandchild;
        }
    }

    private string? _givenName;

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
