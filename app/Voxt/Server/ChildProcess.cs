using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using Voxt.Native;

namespace Voxt.Server;

/// <summary>
/// Job Object에 묶인 자식 프로세스. CREATE_SUSPENDED로 만들어 Job에 넣은 뒤 재개하므로,
/// 자식이 하위 프로세스(venv 런처 → 실제 python)를 만들기 전에 Job에 들어간다.
/// Job 핸들은 이 객체만 가지므로 UI가 강제 종료돼도 OS가 핸들을 닫으며 프로세스 트리 전체가 종료된다.
/// </summary>
internal sealed class ChildProcess : IDisposable
{
    private readonly IntPtr _job;
    private readonly SafeWaitHandle _process;
    private readonly TaskCompletionSource<int> _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private RegisteredWaitHandle? _waitRegistration;
    private ManualResetEvent? _processEvent;
    private bool _disposed;

    public int ProcessId { get; }

    /// <summary>프로세스가 끝나면 종료 코드로 완료된다.</summary>
    public Task<int> Exited => _exited.Task;

    private ChildProcess(IntPtr job, IntPtr process, int pid)
    {
        _job = job;
        _process = new SafeWaitHandle(process, ownsHandle: true);
        ProcessId = pid;
    }

    /// <param name="onStdout">stdout 한 줄마다 (백그라운드 스레드).</param>
    /// <param name="onStderr">stderr 한 줄마다 (백그라운드 스레드).</param>
    public static ChildProcess Start(string exe, IReadOnlyList<string> args, string workingDirectory,
        IReadOnlyDictionary<string, string> extraEnvironment, Action<string> onStdout, Action<string> onStderr)
    {
        IntPtr job = CreateKillOnCloseJob();
        IntPtr outRead = 0, outWrite = 0, errRead = 0, errWrite = 0, env = 0;
        try
        {
            CreatePipe(out outRead, out outWrite);
            CreatePipe(out errRead, out errWrite);
            env = Marshal.StringToHGlobalUni(BuildEnvironmentBlock(extraEnvironment));

            var startup = new Win32.STARTUPINFO
            {
                cb = Marshal.SizeOf<Win32.STARTUPINFO>(),
                dwFlags = Win32.STARTF_USESTDHANDLES,
                hStdInput = IntPtr.Zero,
                hStdOutput = outWrite,
                hStdError = errWrite,
            };
            var commandLine = (BuildCommandLine(exe, args) + "\0").ToCharArray();
            uint flags = Win32.CREATE_SUSPENDED | Win32.CREATE_UNICODE_ENVIRONMENT | Win32.CREATE_NO_WINDOW;
            if (!Win32.CreateProcess(null, commandLine, 0, 0, true, flags, env, workingDirectory, ref startup, out var pi))
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"프로세스를 시작하지 못했습니다: {exe}");

            try
            {
                if (!Win32.AssignProcessToJobObject(job, pi.hProcess))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "프로세스를 Job Object에 넣지 못했습니다.");
            }
            catch
            {
                // Job에 들어가지 못한 일시 정지 프로세스는 직접 종료한다
                Win32.TerminateProcess(pi.hProcess, 1);
                Win32.CloseHandle(pi.hThread);
                Win32.CloseHandle(pi.hProcess);
                throw;
            }
            Win32.ResumeThread(pi.hThread);
            Win32.CloseHandle(pi.hThread);

            // 자식이 쓰는 쪽은 부모에서 닫아야 자식 종료 시 읽기가 EOF로 끝난다
            Win32.CloseHandle(outWrite);
            outWrite = 0;
            Win32.CloseHandle(errWrite);
            errWrite = 0;

            var child = new ChildProcess(job, pi.hProcess, (int)pi.dwProcessId);
            job = 0; // 소유권 이전
            StartReader(outRead, onStdout, "voxt-server-stdout");
            outRead = 0;
            StartReader(errRead, onStderr, "voxt-server-stderr");
            errRead = 0;
            child.WatchExit();
            return child;
        }
        finally
        {
            if (env != 0) Marshal.FreeHGlobal(env);
            foreach (var h in new[] { outRead, outWrite, errRead, errWrite })
            {
                if (h != 0) Win32.CloseHandle(h);
            }
            if (job != 0) Win32.CloseHandle(job);
        }
    }

    private static IntPtr CreateKillOnCloseJob()
    {
        IntPtr job = Win32.CreateJobObject(IntPtr.Zero, null);
        if (job == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), "Job Object를 만들지 못했습니다.");
        var info = new Win32.JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
        info.BasicLimitInformation.LimitFlags = Win32.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
        if (!Win32.SetInformationJobObject(job, Win32.JobObjectExtendedLimitInformation, ref info,
                Marshal.SizeOf<Win32.JOBOBJECT_EXTENDED_LIMIT_INFORMATION>()))
        {
            int error = Marshal.GetLastWin32Error();
            Win32.CloseHandle(job);
            throw new Win32Exception(error, "Job Object를 설정하지 못했습니다.");
        }
        return job;
    }

    private static void CreatePipe(out IntPtr read, out IntPtr write)
    {
        var sa = new Win32.SECURITY_ATTRIBUTES { nLength = Marshal.SizeOf<Win32.SECURITY_ATTRIBUTES>(), bInheritHandle = 1 };
        if (!Win32.CreatePipe(out read, out write, ref sa, 0))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "파이프를 만들지 못했습니다.");
        // 읽는 쪽은 자식에게 상속하지 않는다
        Win32.SetHandleInformation(read, Win32.HANDLE_FLAG_INHERIT, 0);
    }

    private static void StartReader(IntPtr readHandle, Action<string> onLine, string name)
    {
        var stream = new FileStream(new SafeFileHandle(readHandle, ownsHandle: true), FileAccess.Read, 4096, isAsync: false);
        var thread = new Thread(() =>
        {
            using var reader = new StreamReader(stream, new UTF8Encoding(false));
            try
            {
                string? line;
                while ((line = reader.ReadLine()) is not null) onLine(line);
            }
            catch (IOException)
            {
                // 파이프가 끊기면 끝
            }
        })
        { IsBackground = true, Name = name };
        thread.Start();
    }

    private void WatchExit()
    {
        _processEvent = new ManualResetEvent(false) { SafeWaitHandle = new SafeWaitHandle(_process.DangerousGetHandle(), ownsHandle: false) };
        _waitRegistration = ThreadPool.RegisterWaitForSingleObject(_processEvent, (_, _) =>
        {
            int code = Win32.GetExitCodeProcess(_process.DangerousGetHandle(), out uint exitCode) ? unchecked((int)exitCode) : -1;
            _exited.TrySetResult(code);
        }, null, Timeout.Infinite, executeOnlyOnce: true);
    }

    /// <summary>Job 안의 모든 프로세스 ID (테스트·진단용).</summary>
    public IReadOnlyList<int> GetJobProcessIds()
    {
        const int max = 64;
        int size = 8 + IntPtr.Size * max;
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (!Win32.QueryInformationJobObject(_job, Win32.JobObjectBasicProcessIdList, buffer, size, out _)) return [];
            int count = Marshal.ReadInt32(buffer, 4); // NumberOfProcessIdsInList
            var ids = new List<int>(count);
            for (int i = 0; i < count; i++) ids.Add((int)Marshal.ReadIntPtr(buffer, 8 + i * IntPtr.Size));
            return ids;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static string BuildCommandLine(string exe, IEnumerable<string> args) =>
        string.Join(" ", new[] { exe }.Concat(args).Select(Quote));

    private static string Quote(string arg)
    {
        if (arg.Length > 0 && arg.IndexOfAny([' ', '\t', '"']) < 0) return arg;
        // CommandLineToArgvW 규칙: 따옴표 앞 백슬래시는 두 배로
        var sb = new StringBuilder("\"");
        int backslashes = 0;
        foreach (char c in arg)
        {
            if (c == '\\') { backslashes++; continue; }
            if (c == '"') sb.Append('\\', backslashes * 2 + 1).Append('"');
            else sb.Append('\\', backslashes).Append(c);
            backslashes = 0;
        }
        return sb.Append('\\', backslashes * 2).Append('"').ToString();
    }

    private static string BuildEnvironmentBlock(IReadOnlyDictionary<string, string> extra)
    {
        var vars = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry e in Environment.GetEnvironmentVariables())
            vars[(string)e.Key] = (string?)e.Value ?? "";
        foreach (var (k, v) in extra) vars[k] = v;
        var sb = new StringBuilder();
        foreach (var (k, v) in vars) sb.Append(k).Append('=').Append(v).Append('\0');
        return sb.Append('\0').ToString();
    }

    /// <summary>Job을 닫아 프로세스 트리 전체를 종료한다.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _waitRegistration?.Unregister(null);
        Win32.TerminateJobObject(_job, 1);
        Win32.CloseHandle(_job);
        _processEvent?.Dispose();
        _process.Dispose();
    }
}
