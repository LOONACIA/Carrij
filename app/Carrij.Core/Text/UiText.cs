namespace Carrij;

public abstract partial class UiText
{
    public static UiText Current { get; private set; } = new KoreanText(false);

    public abstract string LanguageCode { get; }

    public static string ResolveLanguage(string? systemLanguage, string? setting) => setting switch
    {
        "ko" or "en" => setting,
        _ => systemLanguage?.StartsWith("ko", StringComparison.OrdinalIgnoreCase) == true ? "ko" : "en",
    };

    public static void Initialize(string? systemLanguage, string? setting, bool isMac) =>
        Current = ResolveLanguage(systemLanguage, setting) == "ko" ? new KoreanText(isMac) : new EnglishText(isMac);
}

public sealed partial class KoreanText(bool isMac) : UiText
{
    public override string LanguageCode => "ko";
    private bool IsMac { get; } = isMac;
    private string ThisDeviceSubject => IsMac ? "이 Mac이" : "이 PC가";
    private string ThisDeviceTopic => IsMac ? "이 Mac은" : "이 PC는";
    private string ThisDeviceOr => IsMac ? "이 Mac이나" : "이 PC나";
    private string WithThisDevice => IsMac ? "이 Mac과" : "이 PC와";
    private string ToThisDevice => IsMac ? "이 Mac으로" : "이 PC로";
    private string ServerFolder => IsMac ? "Carrij 앱 안의 server 폴더" : "carrij.exe 옆의 server 폴더";
    private string ReopenApp => IsMac ? "Spotlight(⌘Space)에서 Carrij를 다시 여세요" : "시작 메뉴에서 Carrij를 다시 여세요";
}

public sealed partial class EnglishText(bool isMac) : UiText
{
    public override string LanguageCode => "en";
    private bool IsMac { get; } = isMac;
    private string Device => IsMac ? "this Mac" : "this PC";
    private string ServerFolder => IsMac ? "the server folder inside the Carrij app" : "the server folder next to carrij.exe";
    private string ReopenApp => IsMac ? "open it in Spotlight (⌘Space)" : "open it from the Start menu";
}
