using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;

namespace Carrij.Mac;

public sealed partial class MacProcessLauncher : IServerProcessLauncher
{
    public IServerProcess Start(string exe, IReadOnlyList<string> args, string workingDirectory,
        IReadOnlyDictionary<string, string> extraEnvironment, Action<string> onStdout, Action<string> onStderr)
    {
        exe = Path.GetFullPath(exe, Path.GetFullPath(workingDirectory));
        if (access(exe, 1) != 0) // X_OK
            throw new Win32Exception(Marshal.GetLastPInvokeError(), UiText.Current.ProcessFailed(exe));
        if (!File.Exists(exe)) throw new Win32Exception(13, UiText.Current.NotExecutable(exe));

        using var notify = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "carrij-watch"))
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            ArgumentList = { notify.GetClientHandleAsString(), exe }
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        foreach (var pair in extraEnvironment) start.Environment[pair.Key] = pair.Value;

        var watcher = Process.Start(start) ?? throw new InvalidOperationException(UiText.Current.CannotLaunch);
        int group = 0;
        try
        {
            notify.DisposeLocalCopyOfClientHandle();
            using var reader = new BinaryReader(notify);
            group = reader.ReadInt32();
            if (group <= 0)
                throw new Win32Exception(-group, UiText.Current.ProcessErrno(exe, -group));

            var errorsRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            watcher.OutputDataReceived += (_, e) => { if (e.Data is { } line) onStdout(line); };
            watcher.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is { } line) onStderr(line);
                else errorsRead.TrySetResult();
            };
            watcher.BeginOutputReadLine();
            watcher.BeginErrorReadLine();
            return new Child(watcher, group, errorsRead.Task);
        }
        catch
        {
            using (watcher) Stop(watcher, group);
            throw;
        }
    }

    [LibraryImport("/usr/lib/libSystem.dylib")]
    private static unsafe partial int proc_listchildpids(int pid, int* buffer, int size);

    [LibraryImport("/usr/lib/libSystem.dylib", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int access(string path, int mode);

    [LibraryImport("/usr/lib/libSystem.dylib")]
    private static partial int kill(int pid, int signal);

    private static void Stop(Process watcher, int group)
    {
        watcher.StandardInput.Close();
        // 유한 시간 WaitForExit는 자손이 상속한 출력 파이프의 EOF를 기다리지 않는다.
        if (watcher.WaitForExit(3000)) return;
        if (group > 0) kill(-group, 9);
        try { watcher.Kill(); }
        catch (InvalidOperationException) { } // 이미 종료
    }

    private sealed class Child(Process watcher, int group, Task errorsRead) : IServerProcess
    {
        private int _disposed;
        public int ProcessId { get; } = watcher.Id;
        public Task<int> Exited { get; } = WatchExitAsync(watcher, errorsRead);

        private static async Task<int> WatchExitAsync(Process process, Task errorsRead)
        {
            var exit = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            process.Exited += (_, _) => exit.TrySetResult(process.ExitCode);
            process.EnableRaisingEvents = true;
            int code = await exit.Task.ConfigureAwait(false);
            // 시작 직후 남긴 오류를 읽되, 다른 프로세스가 파이프를 쥐고 있어도 진행한다.
            if (!errorsRead.IsCompleted)
                await Task.WhenAny(errorsRead, Task.Delay(100)).ConfigureAwait(false);
            return code;
        }

        public unsafe IReadOnlyList<int> GetProcessIds()
        {
            if (Exited.IsCompleted) return [];
            var ids = new List<int> { ProcessId };
            for (int i = 0; i < ids.Count; i++)
            {
                for (int capacity = 16; ; capacity *= 2)
                {
                    var children = new int[capacity];
                    int count;
                    fixed (int* buffer = children)
                        count = proc_listchildpids(ids[i], buffer, children.Length * sizeof(int));
                    if (count >= capacity) continue;
                    if (count > 0) ids.AddRange(children[..count]);
                    break;
                }
            }
            return ids;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            Stop(watcher, group);
            // Exited 핸들러가 ExitCode를 읽기 전에 Process를 해제하지 않는다.
            _ = Exited.ContinueWith(_ => watcher.Dispose(), TaskScheduler.Default);
        }
    }
}
