using System.Collections;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Voxt.UI;

/// <summary>
/// 펼칠 수 있는 설정 한 줄 (WinUI CommunityToolkit의 SettingsExpander를 WPF로 옮긴 것).
/// 머리 줄은 <see cref="SettingCard"/>와 같고(아이콘·제목·설명·오른쪽 컨트롤) 오른쪽 끝의 ▾나 머리 줄을 누르면
/// 아래로 <see cref="Rows"/>가 펼쳐진다. 펼칠 것이 없을 때는 <see cref="IsExpandable"/>을 끄면 ▾가 사라진다.
/// 모양은 SettingsWindow.xaml의 스타일이 정한다 (템플릿에 PART_Header·PART_Toggle).
/// </summary>
internal sealed class SettingExpander : SettingCard
{
    public static readonly DependencyProperty IsExpandedProperty = DependencyProperty.Register(nameof(IsExpanded), typeof(bool),
        typeof(SettingExpander), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (d, e) => ((SettingExpander)d).ExpandedChanged?.Invoke((bool)e.NewValue)));

    public static readonly DependencyProperty IsExpandableProperty = DependencyProperty.Register(nameof(IsExpandable), typeof(bool),
        typeof(SettingExpander), new PropertyMetadata(true, (d, e) =>
        {
            if (!(bool)e.NewValue) d.SetCurrentValue(IsExpandedProperty, false);
        }));

    public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(nameof(Rows), typeof(object),
        typeof(SettingExpander), new PropertyMetadata(null, (d, e) =>
        {
            var self = (SettingExpander)d;
            if (e.OldValue is not null) self.RemoveLogicalChild(e.OldValue);
            if (e.NewValue is not null) self.AddLogicalChild(e.NewValue);
        }));

    private FrameworkElement? _header;
    private ToggleButton? _toggle;

    /// <summary>펼침 상태가 바뀔 때 (사용자가 눌렀든 코드가 바꿨든).</summary>
    public event Action<bool>? ExpandedChanged;

    public bool IsExpanded
    {
        get => (bool)GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    /// <summary>false면 ▾를 숨기고 접는다 (지금은 펼쳐 볼 것이 없을 때).</summary>
    public bool IsExpandable
    {
        get => (bool)GetValue(IsExpandableProperty);
        set => SetValue(IsExpandableProperty, value);
    }

    /// <summary>펼치면 머리 줄 아래에 보일 내용 (보통 InnerRow 줄들을 담은 패널).</summary>
    public object? Rows
    {
        get => GetValue(RowsProperty);
        set => SetValue(RowsProperty, value);
    }

    protected override IEnumerator LogicalChildren
    {
        get
        {
            var children = new List<object>();
            var e = base.LogicalChildren;
            while (e?.MoveNext() == true) children.Add(e.Current);
            if (Rows is not null) children.Add(Rows);
            return children.GetEnumerator();
        }
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _header = GetTemplateChild("PART_Header") as FrameworkElement;
        _toggle = GetTemplateChild("PART_Toggle") as ToggleButton;
        // ▾ 단추: 스크린리더가 "음성 인식 서버 펼치기, 접힘/펼침"으로 읽게
        if (_toggle is not null) AutomationProperties.SetName(_toggle, $"{Header} 펼치기");
    }

    /// <summary>머리 줄의 빈 곳(제목·설명)을 눌러도 펼치고 접는다. 오른쪽 컨트롤(콤보 등)을 누른 것은 빼고.</summary>
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (e.Handled || !IsExpandable || _header is null || e.OriginalSource is not DependencyObject source) return;
        if (!IsWithin(source, _header) || (Content is DependencyObject control && IsWithin(source, control))
            || (_toggle is not null && IsWithin(source, _toggle)))
            return;
        SetCurrentValue(IsExpandedProperty, !IsExpanded);
        e.Handled = true;
    }

    private static bool IsWithin(DependencyObject node, DependencyObject ancestor)
    {
        for (var n = node; n is not null; n = n is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(n) : LogicalTreeHelper.GetParent(n))
            if (n == ancestor) return true;
        return false;
    }
}
