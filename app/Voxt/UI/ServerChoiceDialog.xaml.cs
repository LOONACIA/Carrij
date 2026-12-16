using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;

namespace Voxt.UI;

internal enum ServerChoice { None, Local, Remote }

/// <summary>
/// "어디서 받아쓸까요?": 처음 실행에 이 PC에 모델이 없으면 설정 창 위에 띄운다 (설계 §7.2).
/// 이 PC(모델 받기) / 다른 컴퓨터의 서버(찾기) 중 하나를 고르거나 "나중에"로 닫는다. 고른 것은 <see cref="Choice"/>.
/// </summary>
internal partial class ServerChoiceDialog : Window
{
    public ServerChoiceDialog(bool dark)
    {
        InitializeComponent();
        Paper.Apply(Resources, dark);
        LocalButton.Click += (_, _) => Pick(ServerChoice.Local);
        RemoteButton.Click += (_, _) => Pick(ServerChoice.Remote);
        LaterButton.Click += (_, _) => Close();
        // 테두리 없는 창: 종이를 끌어 옮긴다
        Card.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Close();
        };
        Loaded += (_, _) => LocalButton.Focus();
    }

    public ServerChoice Choice { get; private set; }

    /// <summary>이 PC에 받을 모델과 크기 (설정 창이 서버에 물어 채운다).</summary>
    public void SetLocal(string text)
    {
        LocalText.Text = text;
        AutomationProperties.SetName(LocalButton, $"이 PC에서. {text}");
    }

    private void Pick(ServerChoice choice)
    {
        Choice = choice;
        Close();
    }
}
