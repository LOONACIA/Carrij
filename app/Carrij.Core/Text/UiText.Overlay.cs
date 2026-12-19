namespace Carrij;

public abstract partial class UiText
{
    public abstract string StopOrCancel(string? key);
    public abstract string Canceled { get; }
    public abstract string Working { get; }
    public abstract string WaitToRetry { get; }
    public abstract string ChooseFirst { get; }
    public abstract string ChooseInSettings { get; }
    public abstract string ServerError { get; }
    public abstract string CannotRecord { get; }
    public abstract string RecordingDefault { get; }
    public abstract string Recording { get; }
    public abstract string TimeLeft(string? clock, double seconds);
    public abstract string StopRecording(string? clock, string? key);
    public abstract string Interrupted { get; }
    public abstract string StopFailed { get; }
    public abstract string TooShort { get; }
    public abstract string Transcribing { get; }
    public abstract string ServerNotReady { get; }
    public abstract string TryLater { get; }
    public abstract string TimedOut { get; }
    public abstract string TranscriptionFailed { get; }
    public abstract string PairAgain { get; }
    public abstract string TryAgain(string? error);
    public abstract string NoSpeech { get; }
    public abstract string Error { get; }
    public abstract string DictationLocked { get; }
    public abstract string ModelChangeFailed { get; }
    public abstract string Switching { get; }
    public abstract string SwitchingDevice { get; }
    public abstract string NotRemote { get; }
    public abstract string ModelInUse { get; }
    public abstract string RemoteConnected { get; }
    public abstract string TranscribeOn(string? name);
    public abstract string LanguageChanged(string? language);
    public abstract string ModeChanged(string? mode);
    public abstract string MicChanged(string? name);
    public abstract string RecordingLocked { get; }
    public abstract string AppReady { get; }
    public abstract string HoldToTalk(string? key, string? model);
    public abstract string SleepCancel { get; }
    public abstract string ShareChangeFailed { get; }
    public abstract string ReadyStatus(string? model);
    public abstract string ReadyTip(string? model);
    public abstract string Auto { get; }
    public abstract string Korean { get; }
    public abstract string Clean { get; }
    public abstract string Verbatim { get; }
}
