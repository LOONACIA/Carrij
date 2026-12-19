using System.Diagnostics;

namespace Carrij.Mac;

public sealed class MacShell : IShell
{
    internal static ProcessStartInfo OpenCommand(string path) =>
        new("/usr/bin/open") { UseShellExecute = false, ArgumentList = { "--", path } };

    public void Open(string path)
    {
        try { Process.Start(OpenCommand(path))?.Dispose(); }
        catch (Exception ex) { Log.Warn($"열기 실패 {path}: {ex.Message}"); }
    }
}
