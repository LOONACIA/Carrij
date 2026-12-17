namespace Voxt.Mac;

public sealed class MacAppPaths : IAppPaths
{
    private static readonly string Library = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library");

    public string DataDirectory => Path.Combine(Library, "Application Support", "voxt");
    public string LogDirectory => Path.Combine(Library, "Logs", "voxt");
    public string SettingsFile => Path.Combine(DataDirectory, "settings.json");
}
