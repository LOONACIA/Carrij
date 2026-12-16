using Velopack;

namespace Voxt;

/// <summary>
/// 진입점. Velopack 설치 파일이 설치·업데이트·제거 때 이 exe를 특별한 인수로 부르면 그 일만 하고 여기서 끝난다 (설계 §7.2).
/// 그 밖에는 WPF 앱을 띄운다.
/// </summary>
public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build()
            // 제거하면 자동 실행 등록도 지운다 (남기면 로그인할 때마다 없는 파일을 찾는다). 설정·모델(%LOCALAPPDATA%\voxt)은 남긴다
            .OnBeforeUninstallFastCallback(_ =>
            {
                try
                {
                    new Autostart(Environment.ProcessPath ?? "voxt.exe").Disable();
                }
                catch (Exception)
                {
                    // 제거를 막지 않는다
                }
            })
            .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
