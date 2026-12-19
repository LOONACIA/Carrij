namespace Carrij.Server;

/// <summary>
/// 로그는 stderr로 (stdout은 첫 줄 <c>CARRIJ_LISTENING port=N</c>만). 앱이 받아 서버 로그 파일에 남긴다.
/// 받아쓴 내용은 남기지 않는다.
/// </summary>
internal static class Log
{
    private static readonly Lock Gate = new();

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARNING", message);
    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message}: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");

    private static void Write(string level, string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss,fff} {level} carrij: {message}";
        lock (Gate)
        {
            Console.Error.WriteLine(line);
            Console.Error.Flush();
        }
    }
}
