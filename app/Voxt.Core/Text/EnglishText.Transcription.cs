namespace Voxt;

public sealed partial class EnglishText
{
    public override string CleanHelp => "Remove filler words for easier reading";
    public override string VerbatimHelp => "Transcribe exactly what you say";
    public override string FromSettings(string? value) => $"Using the value in settings.json: {value}";
    public override string AutoShort(double seconds, string? language) => $"Auto-detect · {language} for clips under {seconds:0.#} sec";
    public override string AutoHelp => "Detect the spoken language";
    public override string KoreanHelp => "Always transcribe in Korean";
    public override string EnglishHelp => "Always transcribe in English";
    public override string RequestModel(string? model) => $"Asking the server to switch to {model}…";
    public override string SwitchFailed(string? error) => $"Couldn't switch: {error}";
    public override string Pending => "Not connected yet";
    public override string CheckingModel => "Checking";
    public override string PendingHelp => "Once connected, you'll use the remote server's model.";
    public override string Preparing(string? model) => $"The server is preparing {model}. Dictation is unavailable during the first download.";
    public override string SharedModel => "Switching downloads and reloads the model for all PCs using this shared server.";
    public override string RemoteModel => "Switching makes the server download and reload the model for all connected PCs.";
    public override string AccurateHelp => $"Most accurate model. A faster CPU on {Device} speeds up transcription.";
    public override string FastHelp => "Fast and lightweight. Recommended for laptops.";
}
