namespace Voxt.Platform;

internal sealed class WindowsAppPaths : IAppPaths
{
    public string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "voxt");

    public string LogDirectory => Path.Combine(DataDirectory, "logs");
    public string SettingsFile => Path.Combine(DataDirectory, "settings.json");
}
