using Avalonia;
using Carrij.Mac;

namespace Carrij.MacApp;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // 실행 중인 Carrij가 지금의 키보드 권한을 물으려고 띄운 경우 (MacPermissions.Missing)
        if (args is [MacPermissions.CheckArgument])
        {
            MacPermissions.WriteMissing();
            return 0;
        }
        // 한 번에 하나만. 번들을 다시 열면 macOS가 새로 띄우지 않고 실행 중인 앱에 알린다(설정 창을 연다).
        // 터미널에서 실행 파일을 또 띄운 경우만 여기서 막는다 (잠금은 프로세스가 끝나면 풀린다)
        var paths = new MacAppPaths();
        Directory.CreateDirectory(paths.DataDirectory);
        // 끝나는 중인 Carrij(종료 직후 다시 연 경우, macOS가 권한 때문에 끈 직후 등)가 잠금을 놓기까지 몇 초 기다린다.
        // 실행 중인 Carrij를 번들로 다시 열면 macOS가 새로 띄우지 않으므로, 여기서 오래 기다리는 일은 드물다
        FileStream? instance = null;
        for (var deadline = DateTime.UtcNow.AddSeconds(8); instance is null;)
        {
            try
            {
                instance = new FileStream(Path.Combine(paths.DataDirectory, "app.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (DateTime.UtcNow < deadline)
            {
                Thread.Sleep(200);
            }
            catch (IOException)
            {
                StartupSettings.Load(paths, MacLanguage.Preferred, isMac: true);
                Console.Error.WriteLine(UiText.Current.AlreadyRunningMac);
                return 1;
            }
        }
        Log.Init(paths.LogDirectory);
        // 디스플레이가 모두 잠든 채로 시작하면(로그인 직후 화면이 꺼진 Mac 등) 화면 기술이 시작하지 못하고 죽는다.
        // 그동안은 받아쓸 일도 없으므로 화면이 깨어날 때까지 기다린다
        if (!MacWindows.HasActiveDisplay())
        {
            Log.Info("디스플레이가 모두 잠들어 있어 깨어날 때까지 기다림");
            while (!MacWindows.HasActiveDisplay()) Thread.Sleep(TimeSpan.FromSeconds(5));
        }
        using (instance)
        {
            try
            {
                return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
            }
            catch (Exception ex)
            {
                Log.Error("앱을 시작하지 못함", ex);
                Log.Close();
                throw;
            }
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<MacApp>()
            .UsePlatformDetect()
            // Dock에 아이콘을 두지 않는다 (번들의 LSUIElement와 같음. 번들 없이 실행해도)
            .With(new MacOSPlatformOptions { ShowInDock = false });
}
