using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Voxt.Presentation;
using Voxt.Server;

namespace Voxt.Ui;

internal static class UiPlatform
{
    internal static bool IsMac { get; set; } = OperatingSystem.IsMacOS();
}

public partial class SettingsWindow : Window, IDialogs
{
    public static readonly FuncValueConverter<string, Thickness> CapMargin = new(value => Thickness.Parse(value!));

    public bool PromptOnOpen { get; init; } = true;

    public SettingsWindow() => InitializeComponent();

    public SettingsWindow(SettingsService service, SettingsViewModel viewModel) : this()
    {
        viewModel.Microphone.RefreshMicrophones();
        viewModel.Refresh();
        DataContext = viewModel;
        if (UiPlatform.IsMac)
        {
            TitleText.Margin = new Thickness(88, 0, 0, 0);
            MinimizeButton.IsVisible = CloseButton.IsVisible = false;
        }
        else WindowDecorations = WindowDecorations.BorderOnly;
        MinimizeButton.Click += (_, _) => WindowState = WindowState.Minimized;
        CloseButton.Click += (_, _) => Close();
        if (Screens.Primary is { } screen)
            Height = Math.Clamp(screen.WorkingArea.Height / screen.Scaling - 40, MinHeight, Height);
        Loaded += (_, _) =>
        {
            if (PromptOnOpen) Dispatcher.UIThread.Post(PromptServerChoice, DispatcherPriority.Background);
        };

        Server.PropertyChanged += OnServerPropertyChanged;
        DrawServerStatus();
        ModelSegments.PointerEntered += (_, _) => viewModel.RefreshModelLock();
        MicCombo.DropDownOpened += (_, _) => viewModel.Microphone.RefreshMicrophones();
        InitServerPicker();
        Maintenance.ExpandedChanged += expanded =>
        {
            if (expanded) viewModel.InstalledModels.RefreshCommand.Execute(null);
        };
        Activated += (_, _) => viewModel.OnWindowActivated();
        Deactivated += (_, _) => viewModel.OnWindowDeactivated();
        Closed += (_, _) =>
        {
            Server.PropertyChanged -= OnServerPropertyChanged;
            Server.FocusRequested -= OnFocusRequested;
            viewModel.Dispose();
            service.Flush();
        };
    }

    private void OnServerPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Server.StatusState)) DrawServerStatus();
    }

    private void DrawServerStatus()
    {
        ServerDot.Classes.Set("Ready", Server.StatusState == ServerState.Ready);
        ServerDot.Classes.Set("Failed", Server.StatusState == ServerState.Error);
        ServerStatus.Classes.Set("Failed", Server.StatusState == ServerState.Error);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape || DataContext is not SettingsViewModel vm) return;
        var action = vm.HandleEscape();
        if (action == EscapeAction.Ignore) return;
        e.Handled = true;
        if (action == EscapeAction.Close) Close();
    }

    private ServerViewModel Server => ((SettingsViewModel)DataContext!).Server;

    private void InitServerPicker()
    {
        ServerStatusLine.Click += (_, _) =>
        {
            Server.Expand();
            ServerCard.BringIntoView();
            ServerKindCombo.Focus();
        };
        CodeInput.AddHandler(TextInputEvent, (_, e) => e.Handled = e.Text?.All(char.IsAsciiDigit) == false, RoutingStrategies.Tunnel);
        CodeInput.GotFocus += (_, _) => Server.Pairing.CodeFocused = true;
        CodeInput.LostFocus += (_, _) => Server.Pairing.CodeFocused = false;
        Server.FocusRequested += OnFocusRequested;
    }

    private void OnFocusRequested(FocusTarget target)
    {
        switch (target)
        {
            case FocusTarget.Invite:
                Dispatcher.UIThread.Post(() => InvitePanel.BringIntoView());
                break;
            case FocusTarget.PairPanel:
                Dispatcher.UIThread.Post(() =>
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
                if (CodeInput.Text != Server.Pairing.Code) CodeInput.SetCurrentValue(TextBox.TextProperty, Server.Pairing.Code);
                CodeInput.CaretIndex = Server.Pairing.Code.Length;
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
        var dialog = new ServerChoiceDialog(choice) { RequestedThemeVariant = RequestedThemeVariant };
        // IDialogs는 닫힌 직후 선택을 돌려준다. 기다리는 동안에도 창 이벤트를 처리한다.
        // 닫히든 실패하든 대화 상자 작업이 끝나면 기다림을 멈춘다 (Closed만 보면 실패할 때 영영 기다린다)
        var frame = new DispatcherFrame();
        Dim.IsVisible = true;
        try
        {
            var result = dialog.ShowDialog(this);
            if (!result.IsCompleted)
            {
                result.ContinueWith(_ => frame.Continue = false, TaskScheduler.FromCurrentSynchronizationContext());
                Dispatcher.UIThread.PushFrame(frame);
            }
            // 디스패처가 끝나 기다림이 먼저 풀리면 결과를 기다리지 않는다 (UI 스레드에서 막히지 않게)
            if (result.IsCompleted) result.GetAwaiter().GetResult();
        }
        finally
        {
            Dim.IsVisible = false;
        }
    }
}
