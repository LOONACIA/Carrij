using System.Windows.Threading;

namespace Voxt.Platform;

internal sealed class WpfDispatcher(Dispatcher dispatcher) : IUiDispatcher
{
    public bool CheckAccess() => dispatcher.CheckAccess();
    public void Post(Action action) => dispatcher.BeginInvoke(action);
}
