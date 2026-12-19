using Carrij.Client;

namespace Carrij.Platform;

internal sealed class JobObjectLauncher : IServerProcessLauncher
{
    public IServerProcess Start(string exe, IReadOnlyList<string> args, string workingDirectory,
        IReadOnlyDictionary<string, string> extraEnvironment, Action<string> onStdout, Action<string> onStderr) =>
        ChildProcess.Start(exe, args, workingDirectory, extraEnvironment, onStdout, onStderr);
}
