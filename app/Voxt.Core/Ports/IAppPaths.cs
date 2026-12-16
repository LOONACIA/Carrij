namespace Voxt;

public interface IAppPaths
{
    string DataDirectory { get; }
    string LogDirectory { get; }
    string SettingsFile { get; }
}
