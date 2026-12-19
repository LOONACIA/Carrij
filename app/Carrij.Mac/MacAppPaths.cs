namespace Carrij.Mac;

public sealed class MacAppPaths : IAppPaths
{
    private static readonly string Library = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library");

    public string DataDirectory => Path.Combine(Library, "Application Support", "carrij");
    public string LogDirectory => Path.Combine(Library, "Logs", "carrij");
    public string SettingsFile => Path.Combine(DataDirectory, "settings.json");
}
