namespace Carrij.Platform;

internal sealed class WindowsAppPaths : IAppPaths
{
    public string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "carrij");

    public string LogDirectory => Path.Combine(DataDirectory, "logs");
    public string SettingsFile => Path.Combine(DataDirectory, "settings.json");
}
