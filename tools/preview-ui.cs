#!/usr/bin/env dotnet
// Avalonia 공용 화면 미리보기. Headless + Skia로 그려 사용자 화면과 포커스를 건드리지 않는다.
//   dotnet run tools/preview-ui.cs -- <출력 폴더> [장면...]
// 장면 (생략하면 전부)
//   controls  설정 줄·키캡·안내와 아이콘 모음. InkButton에 키보드 포커스를 둔다.
// 장면마다 <장면>-Light.png, <장면>-Dark.png, a11y-<장면>.txt를 남긴다.
#:project ../app/Voxt.Ui/Voxt.Ui.csproj
#:package Avalonia.Headless@12.2.2
#:package Avalonia.Skia@12.2.2
#:property AssemblyName=voxt-preview-ui
#:property PublishAot=false
#:property NuGetAudit=false

using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Voxt.Presentation;
using Voxt.Ui;
using Voxt.Ui.Controls;

if (args.Length == 0 || args.Skip(1).Any(name => name != "controls"))
    throw new ArgumentException("dotnet run tools/preview-ui.cs -- <출력 폴더> [controls]");
var output = Directory.CreateDirectory(args[0]).FullName;
AppBuilder.Configure<Application>().UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();
var app = Application.Current!;
app.Styles.Add(new FluentTheme());
Paper.Apply(app.Resources);
var uri = new Uri("avares://Voxt.Ui/PaperStyles.axaml");
app.Styles.Add(new StyleInclude(uri) { Source = uri });

foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
{
    var scene = new ControlsScene();
    var window = new Window
    {
        RequestedThemeVariant = theme, Width = 600, SizeToContent = SizeToContent.Height,
        Content = scene.Create(), Title = "voxt 설정"
    };
    window.Show();
    Dispatcher.UIThread.RunJobs();
    scene.Edit.Focus(NavigationMethod.Tab);
    Dispatcher.UIThread.RunJobs();
    using var bitmap = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("그릴 수 없습니다.");
    bitmap.Save(Path.Combine(output, $"controls-{theme.Key}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    if (theme == ThemeVariant.Light)
    {
        using var writer = File.CreateText(Path.Combine(output, "a11y-controls.txt"));
        Dump(ControlAutomationPeer.CreatePeerForElement(window)!, writer, 0);
    }
    window.Close();
}

static void Dump(AutomationPeer peer, TextWriter writer, int level)
{
    if (peer is ControlAutomationPeer { Owner.IsEffectivelyVisible: false }) return;
    if (peer.IsControlElement() || peer.IsContentElement())
    {
        writer.Write($"{new string(' ', level * 2)}{peer.GetAutomationControlType()} {peer.GetName()}");
        if (!string.IsNullOrEmpty(peer.GetHelpText())) writer.Write($"  도움말={peer.GetHelpText()}");
        if (peer.GetProvider<IExpandCollapseProvider>() is { } expand) writer.Write($"  {expand.ExpandCollapseState}");
        if (peer.GetProvider<IToggleProvider>() is { } toggle) writer.Write($"  {toggle.ToggleState}");
        if (peer.GetProvider<IValueProvider>() is { } value) writer.Write($"  값={value.Value}");
        if (peer.GetLiveSetting() != AutomationLiveSetting.Off) writer.Write($"  {peer.GetLiveSetting()}");
        if (peer.HasKeyboardFocus()) writer.Write("  포커스");
        writer.WriteLine();
        level++;
    }
    foreach (var child in peer.GetChildren() ?? []) Dump(child, writer, level);
}

sealed class ControlsScene
{
    public Button Edit { get; } = new() { Content = "바꾸기", Classes = { "InkButton" } };

    private static Geometry Icon(string name) =>
        (Geometry)Application.Current!.FindResource("Icon" + name)!;

    private static CheckBox Switch(bool on) => new() { Classes = { "Switch" }, IsChecked = on };

    private static SettingCard Card(string icon, string title, string description, Control content) =>
        new() { Icon = Icon(icon), Header = title, Description = description, Content = content };

    public Control Create()
    {
        var choices = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var language in new[] { "자동", "한국어", "영어" })
            choices.Children.Add(new RadioButton { Classes = { "Segment" }, Content = language, Tag = language });
        Segments.SetValue(choices, "한국어");
        var dim = Card("History", "클립보드 복원", "자동 붙여넣기를 켜면 쓸 수 있습니다.", Switch(true));
        dim.IsEnabled = false;
        dim.Opacity = (double)new RowOpacityConverter().Convert(false, typeof(double), null, System.Globalization.CultureInfo.InvariantCulture);

        var keys = new PlainItems
        {
            ItemsPanel = new Avalonia.Controls.Templates.FuncTemplate<Panel?>(() =>
                new StackPanel { Orientation = Orientation.Horizontal }),
            ItemsSource = new Control[] { Keycap("Ctrl"), new TextBlock { Classes = { "KeyPlus" }, Text = "+" }, Keycap("Win") }
        };
        var rows = new StackPanel
        {
            Children =
            {
                Card("Power", "자동 실행", "로그인할 때 voxt를 시작합니다.", Switch(true)),
                Card("Paste", "자동 붙여넣기", "", Switch(false)),
                dim,
                Card("Language", "받아쓰기 언어", "말할 언어를 고릅니다.", choices),
                Card("Tune", "누르고 있는 시간", "", new Stepper { Maximum = 1000, SmallChange = 50, Value = 300, Text = "300ms" }),
                Card("Settings", "단축키", "받아쓰기를 시작할 키입니다.", Edit),
                Card("Desktop", "마이크", "", new ComboBox { ItemsSource = new[] { "기본 마이크", "외장 마이크" }, SelectedIndex = 0 }),
                Card("Chat", "현재 단축키", "", keys),
                new SettingExpander { Header = "음성 인식 서버", Icon = Icon("Server"), Description = "받아쓸 곳을 고릅니다.",
                    Content = new Button { Content = "연결", Classes = { "InkButton" } } },
                new SettingExpander { Header = "세부 조정", Icon = Icon("Wrench"), IsExpanded = true,
                    Rows = new StackPanel { Children =
                    {
                        new SettingCard { Classes = { "InnerRow" }, Header = "문장 부호", Content = Switch(true) },
                        new SettingCard { Classes = { "InnerRow" }, Header = "자동 줄바꿈", Content = Switch(false) }
                    } } },
                new StackPanel { Margin = new Thickness(18, 14), Spacing = 8, Children =
                {
                    new HintLine { Hint = new Hint("서버에 연결했습니다.") },
                    new HintLine { Hint = new Hint("마이크 입력이 작습니다.", HintTone.Warning) },
                    new HintLine { Hint = new Hint("서버에 연결할 수 없습니다.", HintTone.Error) }
                } },
                Icons()
            }
        };
        return new StackPanel { Margin = new Thickness(24, 0, 24, 24), Children =
        {
            new ContentControl { Classes = { "Chapter" }, Content = "받아쓰기" },
            new ContentControl { Classes = { "Sheet" }, Content = rows }
        } };
    }

    private static Border Keycap(string key) => new()
    {
        Classes = { "Keycap" }, Child = new TextBlock { Classes = { "KeycapText" }, Text = key }
    };

    private static StackPanel Icons()
    {
        var icons = new StackPanel { Margin = new Thickness(18, 0, 18, 16), Spacing = 9, Orientation = Orientation.Horizontal };
        foreach (var name in "ChevronDown ChevronUp ChevronRight Settings Paste Power Desktop History Open Close Chat Language Wrench Minimize Model Server Tune Error Warning Check".Split(' '))
            icons.Children.Add(new PathIcon { Classes = { "Glyph" }, Data = Icon(name) });
        return icons;
    }
}
