namespace Voxt;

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

    internal string? ServerMessage(string? type, string? message) => type switch
    {
        "unauthorized" => ApiUnauthorized,
        "length_required" => ApiLengthRequired,
        "request_too_large" => ApiRequestTooLarge,
        "server_error" => ApiServerError,
        "invalid_request_error" => ApiInvalidRequestError,
        "not_a_device" => ApiNotADevice,
        "busy" => ApiBusy,
        "update_in_progress" => ApiUpdateInProgress,
        "update_unsupported" => ApiUpdateUnsupported,
        "update_failed" => ApiUpdateFailed(message),
        "invalid_model" => ApiInvalidModel,
        "state_broken" => ApiStateBroken,
        "model_in_use" => ModelInUse,
        "delete_failed" => ApiDeleteFailed,
        "model_not_ready" => ApiModelNotReady,
        "invalid_audio" => ApiInvalidAudio,
        "pairing_closed" => ApiPairingClosed,
        "pairing_expired" => ApiPairingExpired,
        "pairing_locked" => ApiPairingLocked,
        "pairing_wrong_code" => ApiPairingWrongCode,
        _ => message,
    };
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
    private string ServerFolder => IsMac ? "voxt 앱 안의 server 폴더" : "voxt.exe 옆의 server 폴더";
    private string ReopenApp => IsMac ? "Spotlight(⌘Space)에서 voxt를 다시 여세요" : "시작 메뉴에서 voxt를 다시 여세요";
}

public sealed partial class EnglishText(bool isMac) : UiText
{
    public override string LanguageCode => "en";
    private bool IsMac { get; } = isMac;
    private string Device => IsMac ? "this Mac" : "this PC";
    private string ServerFolder => IsMac ? "the server folder inside the voxt app" : "the server folder next to voxt.exe";
    private string ReopenApp => IsMac ? "open it in Spotlight (⌘Space)" : "open it from the Start menu";
}
