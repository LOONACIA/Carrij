using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Carrij.Presentation;

namespace Carrij.Ui;

public partial class ServerChoiceDialog : Window
{
    public ServerChoiceDialog() => InitializeComponent();

    public ServerChoiceDialog(ServerChoiceViewModel vm) : this()
    {
        DataContext = vm;
        vm.CloseRequested += Close;
        vm.FocusRequested += OnFocusRequested;
        Closed += (_, _) =>
        {
            vm.CloseRequested -= Close;
            vm.FocusRequested -= OnFocusRequested;
        };
        Card.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(Card).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
        };
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            vm.HandleEscape();
        }, RoutingStrategies.Tunnel);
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
        Dispatcher.UIThread.Post(() => button.Focus());
    }
}
