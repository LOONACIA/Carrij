namespace Carrij;

public abstract partial class UiText
{
    public abstract string CleanHelp { get; }
    public abstract string VerbatimHelp { get; }
    public abstract string FromSettings(string? value);
    public abstract string AutoShort(double seconds, string? language);
    public abstract string AutoHelp { get; }
    public abstract string KoreanHelp { get; }
    public abstract string EnglishHelp { get; }
    public abstract string RequestModel(string? model);
    public abstract string SwitchFailed(string? error);
    public abstract string Pending { get; }
    public abstract string CheckingModel { get; }
    public abstract string PendingHelp { get; }
    public abstract string Preparing(string? model);
    public abstract string SharedModel { get; }
    public abstract string RemoteModel { get; }
    public abstract string AccurateHelp { get; }
    public abstract string FastHelp { get; }
}
