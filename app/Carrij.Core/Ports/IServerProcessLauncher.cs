namespace Carrij;

/// <summary>서버 종료를 감지하고 Dispose할 때 자식 프로세스까지 종료한다.</summary>
public interface IServerProcess : IDisposable
{
    int ProcessId { get; }
    Task<int> Exited { get; } // 끝나면 종료 코드로 완료
    IReadOnlyList<int> GetProcessIds(); // 프로세스 트리 전체 PID (진단·테스트)
}

/// <summary>서버 프로세스를 시작하고 표준 출력과 오류를 전달한다.</summary>
public interface IServerProcessLauncher
{
    /// <summary>한 줄마다 백그라운드 스레드에서 onStdout/onStderr를 부른다. 반환한 객체를 Dispose하면 프로세스 트리 전체가 끝난다.</summary>
    IServerProcess Start(string exe, IReadOnlyList<string> args, string workingDirectory,
        IReadOnlyDictionary<string, string> extraEnvironment, Action<string> onStdout, Action<string> onStderr);
}
