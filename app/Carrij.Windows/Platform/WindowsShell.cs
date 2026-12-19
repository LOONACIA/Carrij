using System.Diagnostics;

namespace Carrij.Platform;

internal sealed class WindowsShell : IShell
{
    public void Open(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn($"열기 실패 {path}: {ex.Message}");
        }
    }
}
