namespace Voxt;

/// <summary>설정의 표준 키 이름과 별개로, 운영체제마다 다른 표시와 단축키 제한.</summary>
public sealed class PlatformConventions
{
    public static PlatformConventions Windows { get; } = new(
        "Windows", "Ctrl", "Win", "Alt",
        ["Alt+Tab", "Alt+F4", "Win+L", "Ctrl+Alt+Delete", "Win+Space"],
        new() { ["Alt+Shift"] = "Alt+Shift는 Windows의 입력 언어 전환 단축키와 겹칩니다." },
        "Windows 기본 마이크", "Windows 시작 시 자동 실행 켬", "voxt.exe 옆의 server 폴더",
        "Windows 시작 시 자동 실행", "로그인하면 트레이에서 바로 대기합니다");

    public static PlatformConventions MacOS { get; } = new(
        "macOS", "Control", "Command", "Option",
        ["Win+Tab", "Win+Space", "Ctrl+Space", "Ctrl+Win+Q", "Win+Shift+3", "Win+Shift+4", "Win+Shift+5"],
        new(), "시스템 기본 마이크", "로그인할 때 자동 실행 켬", "voxt 앱 안의 server 폴더",
        "로그인할 때 자동 실행", "로그인하면 메뉴 막대에서 바로 대기합니다");

    public string ThisDevice => this == MacOS ? "이 Mac" : "이 PC";
    public string ThisDeviceSubject => this == MacOS ? "이 Mac이" : "이 PC가";
    public string ThisDeviceTopic => this == MacOS ? "이 Mac은" : "이 PC는";
    public string ThisDeviceOr => this == MacOS ? "이 Mac이나" : "이 PC나";

    /// <summary>앱을 끈 뒤 다시 여는 곳 (메뉴 막대·트레이 앱이라 Dock·작업 표시줄에 없다).</summary>
    public string ReopenApp => this == MacOS ? "Spotlight(⌘Space)에서 voxt를 다시 여세요" : "시작 메뉴에서 voxt를 다시 여세요";
    public string WithThisDevice => this == MacOS ? "이 Mac과" : "이 PC와";
    public string ToThisDevice => this == MacOS ? "이 Mac으로" : "이 PC로";

    public string OsName { get; }
    public string Ctrl { get; }
    public string Win { get; }
    public string Alt { get; }
    public string Shift => "Shift";
    public string DefaultMicrophone { get; }
    public string AutostartEnabled { get; }
    public string AutostartHeader { get; }
    public string AutostartDescription { get; }
    public string ServerFolder { get; }
    private readonly HashSet<string> _reserved;
    private readonly Dictionary<string, string> _modifierConflicts;

    private PlatformConventions(string osName, string ctrl, string win, string alt,
        string[] reserved, Dictionary<string, string> modifierConflicts,
        string defaultMicrophone, string autostartEnabled, string serverFolder,
        string autostartHeader, string autostartDescription)
    {
        OsName = osName;
        Ctrl = ctrl;
        Win = win;
        Alt = alt;
        _reserved = new(reserved, StringComparer.OrdinalIgnoreCase);
        _modifierConflicts = modifierConflicts;
        DefaultMicrophone = defaultMicrophone;
        AutostartEnabled = autostartEnabled;
        ServerFolder = serverFolder;
        AutostartHeader = autostartHeader;
        AutostartDescription = autostartDescription;
    }

    internal bool IsReserved(string combo) => _reserved.Contains(combo);
    internal string? ModifierConflict(string combo) => _modifierConflicts.GetValueOrDefault(combo);

    internal string ModifierName(string name) => name switch
    {
        "Ctrl" => Ctrl,
        "Win" => Win,
        "Alt" => Alt,
        "Shift" => Shift,
        _ => name,
    };
}
