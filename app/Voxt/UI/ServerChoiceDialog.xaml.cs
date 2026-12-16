using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;

namespace Voxt.UI;

internal enum ServerChoice { None, Local, Remote }

/// <summary>
/// "어디서 받아쓸까요?": 처음 실행에 이 PC에 모델이 없으면 설정 창 위에 띄운다 (설계 §7.2).
/// 이 PC(다음 단계에서 받을 모델을 고름) / 다른 컴퓨터의 서버(찾기·명령으로 연결) 중 하나를 고르거나 "나중에"로 닫는다.
/// 고른 것은 <see cref="Choice"/>와 <see cref="Model"/>.
/// </summary>
internal partial class ServerChoiceDialog : Window
{
    public ServerChoiceDialog(bool dark, string recommended)
    {
        InitializeComponent();
        Paper.Apply(Resources, dark);
        Model20Pick.Visibility = recommended == "2.0" ? Visibility.Visible : Visibility.Collapsed;
        ModelNanoPick.Visibility = recommended == "nano" ? Visibility.Visible : Visibility.Collapsed;
        LocalButton.Click += (_, _) => ShowModelStep();
        RemoteButton.Click += (_, _) => Pick(ServerChoice.Remote, null);
        LaterButton.Click += (_, _) => Close();
        Model20Button.Click += (_, _) => Pick(ServerChoice.Local, "2.0");
        ModelNanoButton.Click += (_, _) => Pick(ServerChoice.Local, "nano");
        BackButton.Click += (_, _) => ShowPlaceStep();
        // 테두리 없는 창: 종이를 끌어 옮긴다
        Card.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            if (ModelStep.Visibility == Visibility.Visible) ShowPlaceStep(); // 모델 고르기에서 Esc는 뒤로
            else Close();
        };
        Loaded += (_, _) => LocalButton.Focus();
    }

    public ServerChoice Choice { get; private set; }

    /// <summary>이 PC를 골랐을 때 받을 모델 (2.0·nano).</summary>
    public string? Model { get; private set; }

    /// <summary>모델마다 이 PC에 받을 크기 (설정 창이 서버 실행 파일에 물어 채운다). 다 있으면 0.</summary>
    public void SetModelText(string model, string text)
    {
        var (block, button, name) = model == "nano" ? (ModelNanoText, ModelNanoButton, "nano") : (Model20Text, Model20Button, "2.0");
        block.Text = text;
        AutomationProperties.SetName(button, $"{name}. {text}");
    }

    public void ShowModelStep()
    {
        PlaceStep.Visibility = Visibility.Collapsed;
        ModelStep.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() => (Model20Pick.Visibility == Visibility.Visible ? Model20Button : ModelNanoButton).Focus());
    }

    private void ShowPlaceStep()
    {
        ModelStep.Visibility = Visibility.Collapsed;
        PlaceStep.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() => LocalButton.Focus());
    }

    private void Pick(ServerChoice choice, string? model)
    {
        Choice = choice;
        Model = model;
        Close();
    }
}
