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
    [ObservableProperty] private string _remoteText = "";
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
            "clean" => "군더더기를 정리해 읽기 좋게 받아씁니다",
            "verbatim" => "말한 그대로 받아씁니다",
            _ => $"설정 파일의 값을 씁니다: {Settings.TranscriptMode}",
        };
    }

    private string GetLanguageDescription() => Settings.Language.ToLowerInvariant() switch
    {
        "auto" when Settings.ShortClipSeconds > 0 =>
            $"알아서 감지합니다 · {Settings.ShortClipSeconds:0.#}초 미만은 {DisplayNames.LanguageName(Settings.ShortClipLanguage)}로",
        "auto" => "말한 언어를 알아서 감지합니다",
        "ko" => "항상 한국어로 받아씁니다",
        "en" => "항상 영어로 받아씁니다",
        _ => $"설정 파일의 값을 씁니다: {Settings.Language}",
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
        _modelNotice = $"서버에 {model}로 바꾸라고 보내는 중…";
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
            _modelNotice = ex is ServerRejectedException rejected ? Messages.WithoutStatus(rejected.Message) : $"바꾸지 못했습니다: {TranscriptionClient.DescribeError(ex)}";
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
                RemoteText = name ?? (pending ? "연결 전" : "확인 중");
                RemoteTextFaint = name is null;
            }
            Description = _modelNotice
                ?? (pending ? "원격 서버에 연결되면 그 서버의 모델을 씁니다"
                    : _remoteModelRequested is not null ? $"서버가 {_remoteModelRequested}을 준비하는 중입니다 (처음이면 받는 동안 받아쓸 수 없음)"
                    : dictation.IsSharing ? "공유하는 동안은 이 서버를 쓰는 모든 PC에 적용됩니다. 바꾸면 모델을 받아 다시 불러옵니다"
                    : "이 서버를 쓰는 모든 PC에 적용됩니다. 바꾸면 서버가 모델을 받아 다시 불러옵니다");
        }
        else
        {
            SetProperty(ref _selectedModel, Settings.Server.Model, nameof(SelectedModel));
            var reason = dictation.ModelLockReason();
            SegmentsEnabled = reason is null;
            Description = reason ?? Settings.Server.Model.ToLowerInvariant() switch
            {
                "2.0" => $"정확합니다. {dictation.Conventions.ThisDevice}의 CPU가 넉넉하면 이쪽",
                "nano" => "가볍고 빠릅니다. 노트북이면 이쪽",
                _ => $"설정 파일의 값을 씁니다: {Settings.Server.Model}",
            };
        }
    }
}
