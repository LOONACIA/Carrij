using Avalonia;
using Velopack;
using Carrij.Platform;

namespace Carrij.WinApp;

/// <summary>
/// 진입점. Velopack 설치 파일이 설치·업데이트·제거 때 특별한 인수로 부르면 그 일만 하고 끝난다 (설계 §7.2).
/// 그 밖에는 한 번에 하나만 Avalonia 앱을 띄운다.
/// </summary>
public static class Program
{
    // 같은 사용자 세션에서 Carrij를 한 번만 실행한다.
    internal const string SingleInstanceName = @"Local\carrij-single-instance";
    internal const string ShowSettingsEventName = @"Local\carrij-show-settings";

    [STAThread]
    public static int Main(string[] args)
    {
        VelopackApp.Build()
            .SetAutoApplyOnStartup(false)
            // 제거하면 자동 실행 등록도 지운다. 설정·모델(%LOCALAPPDATA%\carrij)은 남긴다
            .OnBeforeUninstallFastCallback(_ =>
            {
                try
                {
                    new Autostart(Environment.ProcessPath ?? "carrij.exe").Disable();
                }
                catch (Exception)
                {
                    // 제거를 막지 않는다
                }
            })
            .Run();

        using var instance = AcquireInstance(args is ["--wait-for-exit", _]);
        if (instance is null)
        {
            // 이미 실행 중인 Carrij에 설정 창을 열라고 알린다 (실행 파일을 다시 실행하면 설정 창이 뜬다)
            try
            {
                using var signal = EventWaitHandle.OpenExisting(ShowSettingsEventName);
                signal.Set();
            }
            catch (Exception ex) when (ex is WaitHandleCannotBeOpenedException or UnauthorizedAccessException)
            {
                StartupSettings.Load(new WindowsAppPaths(), () => System.Globalization.CultureInfo.CurrentUICulture.Name, isMac: false);
                NativeMethods.MessageBox(0, UiText.Current.AlreadyRunning, "Carrij", NativeMethods.MB_ICONINFORMATION);
            }
            return 0;
        }

        var paths = new WindowsAppPaths();
        Log.Init(paths.LogDirectory);
        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
        }
        catch (Exception ex)
        {
            Log.Error("앱을 시작하지 못함", ex);
            throw;
        }
        finally
        {
            Log.Info("Carrij 종료");
            Log.Close();
            instance.ReleaseMutex();
        }
    }

    private static Mutex? AcquireInstance(bool restarting)
    {
        Mutex? mutex = null;
        try
        {
            mutex = new Mutex(false, SingleInstanceName);
            if (mutex.WaitOne(restarting ? TimeSpan.FromSeconds(30) : TimeSpan.Zero)) return mutex;
        }
        catch (AbandonedMutexException) { return mutex; }
        catch (Exception ex) when (ex is UnauthorizedAccessException or WaitHandleCannotBeOpenedException or IOException) { }
        mutex?.Dispose();
        return null;
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<WinApp>().UsePlatformDetect();
}
