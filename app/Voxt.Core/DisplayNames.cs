namespace Voxt;

public static class DisplayNames
{
    public static string LanguageName(string code) => code.ToLowerInvariant() switch
    {
        "auto" => UiText.Current.Auto,
        "ko" => UiText.Current.Korean,
        "en" => "English",
        _ => code,
    };

    /// <summary>받아쓰기 방식(transcript_mode)의 화면 이름. 설정 창의 선택지와 같은 말.</summary>
    public static string ModeName(string mode) => mode.ToLowerInvariant() switch
    {
        "clean" => UiText.Current.Clean,
        "verbatim" => UiText.Current.Verbatim,
        _ => mode,
    };

    public static string ModelName(string? model) =>
        model?.Split('/').LastOrDefault()?.Replace("cohere-transcribe-", "") ?? "?";

    public static string? ModelAlias(string? model) => model is { } m
        ? m.Contains("nano", StringComparison.OrdinalIgnoreCase) ? "nano" : m.Contains("transcribe-2.0", StringComparison.OrdinalIgnoreCase) ? "2.0" : null
        : null;

    /// <summary>예: "2.0, GPU". 외부 서버면 "2.0, GPU, 맥미니"처럼 서버 이름(없으면 "외부 서버")을 붙인다.</summary>
    public static string ShortModel(string? model, string? device, string? serverUrl, string? serverName)
    {
        model = ModelName(model);
        // webgpu: 지금 서버(인코더를 GPU에서). cuda·mps: 예전 Python 서버
        device = device is { } d && (d.StartsWith("webgpu", StringComparison.OrdinalIgnoreCase)
                                           || d.StartsWith("cuda", StringComparison.OrdinalIgnoreCase) || d.StartsWith("mps", StringComparison.OrdinalIgnoreCase))
            ? "GPU" : "CPU";
        if (string.IsNullOrWhiteSpace(serverUrl)) return $"{model}, {device}";
        return $"{model}, {device}, {(string.IsNullOrWhiteSpace(serverName) ? UiText.Current.RemoteServer : serverName)}";
    }
}
