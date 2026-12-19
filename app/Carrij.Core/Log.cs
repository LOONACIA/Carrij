using System.Text;

namespace Carrij;

/// <summary>
/// %LOCALAPPDATA%\carrij\logs\carrij.log에 남기는 간단한 로그. 받아쓴 텍스트는 남기지 않는다.
/// </summary>
public static class Log
{
    private const long MaxBytes = 5 * 1024 * 1024;
    private static readonly Lock Gate = new();
    private static StreamWriter? _writer;

    public static string Directory { get; private set; } = "";
    public static string FilePath { get; private set; } = "";

    public static void Init(string directory)
    {
        Directory = directory;
        FilePath = Path.Combine(directory, "carrij.log");
        try
        {
            System.IO.Directory.CreateDirectory(directory);
            var info = new FileInfo(FilePath);
            if (info.Exists && info.Length > MaxBytes)
                File.Move(FilePath, Path.Combine(directory, "carrij.old.log"), overwrite: true);
            _writer = new StreamWriter(new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false))
            {
                AutoFlush = true,
            };
        }
        catch
        {
            _writer = null; // 로그를 못 남겨도 앱은 동작한다
        }
    }

    public static void Info(string message) => Write("INFO", message);

    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message}: {ex}");

    /// <summary>서버 프로세스의 출력 한 줄.</summary>
    public static void Server(string line) => Write("SERVER", line);

    private static void Write(string level, string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {level} {message}";
        lock (Gate)
        {
            try
            {
                _writer?.WriteLine(line);
            }
            catch
            {
                // 디스크 오류는 무시
            }
        }
        System.Diagnostics.Debug.WriteLine(line);
    }

    public static void Close()
    {
        lock (Gate)
        {
            _writer?.Dispose();
            _writer = null;
        }
    }
}
