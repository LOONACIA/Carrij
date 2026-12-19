namespace Carrij;

/// <summary>앱 데이터와 로그 폴더, 설정 파일 경로를 제공한다.</summary>
public interface IAppPaths
{
    string DataDirectory { get; }
    string LogDirectory { get; }
    string SettingsFile { get; }
}
