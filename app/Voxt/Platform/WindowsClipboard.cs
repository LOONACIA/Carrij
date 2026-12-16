using System.Runtime.InteropServices;
using Voxt.Presentation;

namespace Voxt.Platform;

internal sealed class WindowsClipboard : IClipboard
{
    public bool TrySetText(string text)
    {
        try
        {
            System.Windows.Clipboard.SetText(text);
            return true;
        }
        catch (ExternalException)
        {
            return false;
        }
    }
}
