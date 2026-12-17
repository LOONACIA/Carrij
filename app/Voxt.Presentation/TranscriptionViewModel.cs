using CommunityToolkit.Mvvm.ComponentModel;
using Voxt.Client;

namespace Voxt.Presentation;

public sealed partial class TranscriptionViewModel(SettingsService settings, DictationService dictation,
    IUiDispatcher dispatcher, ServerViewModel server, Action refreshModelLock) : ObservableObject
{
    private AppSettings Settings => settings.Current;

    private string _selectedModel = "";
    public string SelectedModel
    {
        get => _selectedModel;
        set
        {
            if (SetProperty(ref _selectedModel, value)) OnModelChanged(value);
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RemoteVisible))]
    private bool _segmentsVisible;

    /// <summary>모델 칸 대신 서버가 쓰는 모델 이름을 글자로 보이는지.</summary>
    public bool RemoteVisible => !SegmentsVisible;
    [ObservableProperty] private bool _segmentsEnabled;
    public string RemoteName => UiText.Current.ModelName(RemoteText);
    [ObservableProperty, NotifyPropertyChangedFor(nameof(RemoteName))] private string _remoteText = "";
    [ObservableProperty] private bool _remoteTextFaint;
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private string _language = "";
    [ObservableProperty] private string _mode = "";
    [ObservableProperty] private string _languageDescription = "";
    [ObservableProperty] private string _modeDescription = "";

    partial void OnLanguageChanged(string value)
    {
        if (!string.Equals(value, Settings.Language, StringComparison.OrdinalIgnoreCase))
            dictation.SetLanguage(value, announce: false);
    }

    partial void OnModeChanged(string value)
    {
        if (!string.Equals(value, Settings.TranscriptMode, StringComparison.OrdinalIgnoreCase))
            dictation.SetTranscriptMode(value, announce: false);
    }

    internal void RefreshLanguageAndMode()
    {
        Language = Settings.Language;
        Mode = Settings.TranscriptMode;
        LanguageDescription = GetLanguageDescription();
        ModeDescription = Settings.TranscriptMode.ToLowerInvariant() switch
        {
            "clean" => UiText.Current.CleanHelp,
            "verbatim" => UiText.Current.VerbatimHelp,
            _ => UiText.Current.FromSettings(Settings.TranscriptMode),
        };
    }

    private string GetLanguageDescription() => Settings.Language.ToLowerInvariant() switch
    {
        "auto" when Settings.ShortClipSeconds > 0 =>
            UiText.Current.AutoShort(Settings.ShortClipSeconds, DisplayNames.LanguageName(Settings.ShortClipLanguage)),
        "auto" => UiText.Current.AutoHelp,
        "ko" => UiText.Current.KoreanHelp,
        "en" => UiText.Current.EnglishHelp,
        _ => UiText.Current.FromSettings(Settings.Language),
    };

    /// <summary>원격 서버에 바꾸라고 보낸 모델 (서버가 준비될 때까지 모델 칸에 이것을 고른 채로 둔다).</summary>
    private string? _remoteModelRequested;
    private string? _modelNotice;

    private void OnModelChanged(string value)
    {
        if (dictation.IsRemote || dictation.IsSharing)
        {
            SetRemoteModel(value);
            return;
        }
        if (string.Equals(value, Settings.Server.Model, StringComparison.OrdinalIgnoreCase)) return;
        if (dictation.ModelLockReason() is not null)
        {
            dispatcher.Post(refreshModelLock); // 원래 값으로 되돌리고 이유를 보여 준다
            return;
        }
        dictation.SwitchModel(value);
    }

    /// <summary>원격 서버의 모델을 바꾼다: 그 서버를 쓰는 모든 PC에 적용되고, 서버가 받고 불러오는 동안은 받아쓸 수 없다.</summary>
    private async void SetRemoteModel(string model)
    {
        var current = _remoteModelRequested ?? dictation.ServerModelAlias;
        if (string.Equals(model, current, StringComparison.OrdinalIgnoreCase)) return;
        if (dictation.ModelLockReason() is { } reason)
        {
            _modelNotice = reason;
            dispatcher.Post(refreshModelLock);
            return;
        }
        _remoteModelRequested = model;
        _modelNotice = UiText.Current.RequestModel(model);
        refreshModelLock();
        try
        {
            await dictation.SetRemoteModelAsync(model, CancellationToken.None);
            _modelNotice = null;
        }
        catch (Exception ex)
        {
            Log.Warn($"원격 서버의 모델을 바꾸지 못함: {ex.Message}");
            _remoteModelRequested = null;
            _modelNotice = ex is ServerRejectedException rejected ? Messages.WithoutStatus(rejected.Message) : UiText.Current.SwitchFailed(TranscriptionClient.DescribeError(ex));
        }
        refreshModelLock();
    }

    public void Refresh()
    {
        // 원격 서버면 모델은 서버 쪽 설정을 따르므로, 이 PC의 선택지 대신 서버가 실제로 쓰는 모델을 보여 준다
        // "원격 서버"를 골라 페어링을 기다리는 동안도 같다: 실제로는 아직 이 PC의 모델이 돌지만, 여기서 바꾸면
        // 원격 서버의 모델을 바꾸는 것처럼 보이고 곧 쓰지 않을 로컬 서버만 다시 시작하므로 고르지 못하게 한다
        bool remote = dictation.IsRemote || dictation.IsSharing; // 공유하는 동안도 모델은 서버가 정한다
        bool pending = !remote && server.WantRemote;
        // 원격 서버의 모델: 서버가 쓰는 모델을 고른 채로 보이고, 바꾸면 서버에 보낸다 (그 서버를 쓰는 모든 PC에 적용)
        var alias = remote ? dictation.ServerModelAlias : null;
        if (alias is not null && (_remoteModelRequested is null || string.Equals(alias, _remoteModelRequested, StringComparison.OrdinalIgnoreCase)))
            _remoteModelRequested = null; // 서버가 바꾼 모델로 준비됐다
        var shown = _remoteModelRequested ?? alias;
        bool segments = !pending && (!remote || shown is not null);
        SegmentsVisible = segments;
        if (remote || pending)
        {
            if (segments)
            {
                // 서버 상태는 다른 스레드에서 바뀐다. 별칭을 다시 읽어 비교하면 방금 본 값을 서버에 되보낼 수 있다.
                SetProperty(ref _selectedModel, shown!, nameof(SelectedModel));
                SegmentsEnabled = dictation.ModelLockReason() is null;
            }
            else
            {
                var name = remote ? dictation.ServerModelName : null;
                RemoteText = name ?? (pending ? UiText.Current.Pending : UiText.Current.CheckingModel);
                RemoteTextFaint = name is null;
            }
            Description = _modelNotice
                ?? (pending ? UiText.Current.PendingHelp
                    : _remoteModelRequested is not null ? UiText.Current.Preparing(_remoteModelRequested)
                    : dictation.IsSharing ? UiText.Current.SharedModel
                    : UiText.Current.RemoteModel);
        }
        else
        {
            SetProperty(ref _selectedModel, Settings.Server.Model, nameof(SelectedModel));
            var reason = dictation.ModelLockReason();
            SegmentsEnabled = reason is null;
            Description = reason ?? Settings.Server.Model.ToLowerInvariant() switch
            {
                "2.0" => UiText.Current.AccurateHelp,
                "nano" => UiText.Current.FastHelp,
                _ => UiText.Current.FromSettings(Settings.Server.Model),
            };
        }
    }
}
