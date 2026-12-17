using Avalonia;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;

namespace Voxt.Ui;

/// <summary>앱과 미리보기가 함께 쓰는 화면 준비. 테마·색·글꼴·공용 스타일은 여기서만 붙인다.</summary>
public static class UiTheme
{
    public static void Apply(Application app)
    {
        app.Styles.Add(new FluentTheme());
        VoxtTheme.Apply(app.Resources);
        var uri = new Uri("avares://Voxt.Ui/VoxtStyles.axaml");
        app.Styles.Add(new StyleInclude(uri) { Source = uri });
    }
}
