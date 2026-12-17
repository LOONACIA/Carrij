using System.Windows;
using Voxt.Presentation;

namespace Voxt.UI;

internal partial class SettingsWindow
{
    private ServerViewModel Server => _viewModel.Server;

    private void InitServerPicker()
    {
        ServerStatusLine.Click += (_, _) =>
        {
            Server.Expand();
            ServerCard.BringIntoView();
            ServerKindCombo.Focus();
        };
        CodeInput.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsAsciiDigit);
        CodeInput.GotKeyboardFocus += (_, _) => Server.Pairing.CodeFocused = true;
        CodeInput.LostKeyboardFocus += (_, _) => Server.Pairing.CodeFocused = false;
        Server.FocusRequested += OnFocusRequested;
        Server.Search.PropertyChanged += OnPickerPropertyChanged;
        Server.Invite.PropertyChanged += OnPickerPropertyChanged;
        Server.Pairing.PropertyChanged += OnPickerPropertyChanged;
    }

    private void OnPickerPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Server.Search.SearchHint): DrawHint(ServerSearchHint, Server.Search.SearchHint); break;
            case nameof(Server.Invite.InviteHint): DrawHint(InviteHint, Server.Invite.InviteHint); break;
            case nameof(Server.Pairing.PairHint): DrawHint(PairHint, Server.Pairing.PairHint); break;
        }
    }

    private void OnFocusRequested(FocusTarget target)
    {
        switch (target)
        {
            case FocusTarget.Invite:
                Dispatcher.BeginInvoke(() => InvitePanel.BringIntoView());
                break;
            case FocusTarget.PairPanel:
                Dispatcher.BeginInvoke(() =>
                {
                    PairPanel.BringIntoView();
                    CodeInput.Focus();
                });
                break;
            case FocusTarget.Code:
                CodeInput.Focus();
                break;
            case FocusTarget.CodeEnd:
                // 숫자만 남긴 값을 칸에도 쓰고 커서를 끝으로 (바인딩이 값을 쓰는 중에는 칸이 따라오지 않을 수 있다)
                if (CodeInput.Text != Server.Pairing.Code) CodeInput.Text = Server.Pairing.Code;
                CodeInput.CaretIndex = CodeInput.Text.Length;
                break;
            case FocusTarget.ManualAddress:
                ManualAddress.Focus();
                ManualAddress.SelectAll();
                break;
        }
    }

    public void PromptServerChoice()
    {
        if (!IsVisible || Server.PromptServerChoice(this) != ServerChoice.Remote) return;
        ServerCard.BringIntoView();
        SearchButton.Focus();
    }

    void IDialogs.ShowServerChoice(ServerChoiceViewModel choice)
    {
        var dialog = new ServerChoiceDialog(choice, Paper.SystemIsDark()) { Owner = this };
        Dim.Visibility = Visibility.Visible;
        try
        {
            dialog.ShowDialog();
        }
        finally
        {
            Dim.Visibility = Visibility.Collapsed;
        }
    }
}
