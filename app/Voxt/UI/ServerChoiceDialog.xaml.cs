using System.Windows;
using System.Windows.Input;
using Voxt.Presentation;

namespace Voxt.UI;

/// <summary>
/// "어디서 받아쓸까요?": 처음 실행에 이 PC에 모델이 없으면 설정 창 위에 띄운다 (설계 §7.2).
/// 이 PC(다음 단계에서 받을 모델을 고름) / voxt 서버에 연결(찾기·명령으로 연결) 중 하나를 고르거나 "나중에"로 닫는다.
/// </summary>
internal partial class ServerChoiceDialog : Window
{
    public ServerChoiceDialog(ServerChoiceViewModel vm, bool dark)
    {
        InitializeComponent();
        Paper.Apply(Resources, dark);
        DataContext = vm;
        void OnHintChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(vm.LocalServerHint))
                SettingsWindow.DrawHint(LocalServerHint, vm.LocalServerHint);
        }
        SettingsWindow.DrawHint(LocalServerHint, vm.LocalServerHint);
        vm.PropertyChanged += OnHintChanged;
        vm.CloseRequested += Close;
        vm.FocusRequested += OnFocusRequested;
        Closed += (_, _) =>
        {
            vm.PropertyChanged -= OnHintChanged;
            vm.CloseRequested -= Close;
            vm.FocusRequested -= OnFocusRequested;
        };
        // 테두리 없는 창: 종이를 끌어 옮긴다
        Card.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            vm.HandleEscape();
        };
        Loaded += (_, _) => LocalButton.Focus();
    }

    private void OnFocusRequested(ServerChoiceFocus target)
    {
        var button = target switch
        {
            ServerChoiceFocus.Model20 => Model20Button,
            ServerChoiceFocus.ModelNano => ModelNanoButton,
            _ => LocalButton,
        };
        Dispatcher.BeginInvoke(() => button.Focus());
    }
}
