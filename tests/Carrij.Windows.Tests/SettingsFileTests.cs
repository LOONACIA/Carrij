using Microsoft.Win32;

namespace Carrij.Tests;

/// <summary>실제 Run 키 대신 HKCU\Software\carrij-tests-…\ 아래의 임시 키를 쓴다.</summary>
public class AutostartTests : IDisposable
{
    private readonly string _root = @"Software\carrij-tests-" + Guid.NewGuid().ToString("N");
    private const string Exe = @"C:\Apps\carrij\carrij.exe";

    [Fact]
    public void Enable_and_disable()
    {
        var autostart = new Autostart(Exe, _root);
        Assert.Equal(AutostartState.Off, autostart.GetState());
        autostart.Enable();
        Assert.Equal(AutostartState.On, autostart.GetState());
        using (var run = Registry.CurrentUser.OpenSubKey(_root + @"\Run"))
            Assert.Equal("\"C:\\Apps\\carrij\\carrij.exe\"", run!.GetValue("Carrij"));
        autostart.Disable();
        Assert.Equal(AutostartState.Off, autostart.GetState());
    }

    [Fact]
    public void Other_path_is_reported_and_replaced_on_enable()
    {
        new Autostart(@"D:\old\carrij.exe", _root).Enable();
        var autostart = new Autostart(Exe, _root);
        Assert.Equal(AutostartState.OtherPath, autostart.GetState());
        autostart.Enable();
        Assert.Equal(AutostartState.On, autostart.GetState());
    }

    [Fact]
    public void Task_manager_disable_is_detected_and_cleared_on_enable()
    {
        var autostart = new Autostart(Exe, _root);
        autostart.Enable();
        using (var approved = Registry.CurrentUser.CreateSubKey(_root + @"\Explorer\StartupApproved\Run"))
            approved.SetValue("Carrij", new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 }, RegistryValueKind.Binary);
        Assert.Equal(AutostartState.DisabledInTaskManager, autostart.GetState());

        using (var approved = Registry.CurrentUser.CreateSubKey(_root + @"\Explorer\StartupApproved\Run"))
            approved.SetValue("Carrij", new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
        Assert.Equal(AutostartState.On, autostart.GetState());

        using (var approved = Registry.CurrentUser.CreateSubKey(_root + @"\Explorer\StartupApproved\Run"))
            approved.SetValue("Carrij", new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
        autostart.Enable();
        Assert.Equal(AutostartState.On, autostart.GetState());
    }

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_root, throwOnMissingSubKey: false);
}
