using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Voxt.Client;

namespace Voxt.Presentation;

public enum FocusTarget { Invite, PairPanel, Code, ManualAddress, CodeEnd }

public sealed partial class ServerViewModel : ObservableObject, IDisposable
{
    private readonly DictationService dictation;
    private readonly Action refreshModelLock;
    private readonly Func<ServerSettings, string?, Task<LocalModelStatus?>> _query;
    private AppSettings Settings { get; }
    public ServerSearchViewModel Search { get; }
    public PairingViewModel Pairing { get; }
    public InviteViewModel Invite { get; }

    public ServerViewModel(SettingsService settings, DictationService dictation, Action refreshModelLock,
        IUiDispatcher dispatcher, IClipboard clipboard, TimeProvider time,
        Func<ServerSettings, string?, Task<LocalModelStatus?>>? query = null)
    {
        Settings = settings.Current;
        this.dictation = dictation;
        this.refreshModelLock = refreshModelLock;
        _query = query ?? ((server, model) => ServerHost.QueryLocalModelAsync(server, model: model));
        Search = new(this, Settings, dictation, dispatcher, refreshModelLock);
        Pairing = new(this, dictation);
        Invite = new(this, dictation, dispatcher, clipboard, time, refreshModelLock);
    }

    public event Action<FocusTarget>? FocusRequested;
    internal void RequestFocus(FocusTarget target) => FocusRequested?.Invoke(target);

    public void Expand()
    {
        if (CanExpand) IsExpanded = true;
    }

    public void Dispose()
    {
        Search.Stop();
        Pairing.Stop();
        Invite.Dispose();
    }

    public string DeviceName => dictation.Conventions.ThisDevice;
    public string LocalModelName => $"{dictation.Conventions.ThisDevice}에 받을 모델";
    public string InstallDescription => $"Mac 터미널에 붙여 넣으면 서버를 설치하고 {dictation.Conventions.WithThisDevice} 연결합니다. 이미 설치한 서버는 아래 목록에서 고르세요.";
    public string CopiedDescription => $"명령을 복사했습니다. 명령이 끝나면 {dictation.Conventions.ThisDeviceSubject} 서버를 찾아 저절로 연결합니다. 설정 창은 닫아도 됩니다.";
    public string PairDescription => $"이미 설치한 서버에 {dictation.Conventions.ThisDevice}만 연결할 때는 더 짧게:";
    public string RestartHelp => $"{dictation.Conventions.ThisDevice}에서 실행하는 음성 인식 서버를 껐다 켭니다";

    [ObservableProperty] private Hint _localServerHint = Hint.Empty;

    public bool WantRemote { get; set; }
    public string? ServerNotice { get; set; }
    [ObservableProperty] private bool _wantLocal;
    public LocalModelStatus? LocalModel { get; set; }
    public string? LocalModelKey { get; set; }
    public bool QueryingModel { get; private set; }
    public bool ServerOff => !dictation.IsRemote && !Settings.Server.RunLocal;

    [ObservableProperty] private string _description = "";
    [ObservableProperty] private bool _canExpand;
    [ObservableProperty] private bool _isExpanded;
    [ObservableProperty] private bool _pickerVisible;
    [ObservableProperty] private bool _restartEnabled;
    [ObservableProperty] private bool _downloadVisible;
    [ObservableProperty] private string _localConfirmText = "";
    [ObservableProperty] private string _localConfirmLabel = "받기";
    [ObservableProperty] private ServerState _statusState;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusName))]
    private string _statusText = "";
    public string StatusName => $"서버 상태: {StatusText}";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ErrorVisible))]
    private string? _errorText;
    public bool ErrorVisible => !string.IsNullOrEmpty(ErrorText);
    [ObservableProperty] private Hint _errorHint = Hint.Empty;

    partial void OnWantLocalChanged(bool value)
    {
        if (value) _ = Search.FindLocalAsync(hint => LocalServerHint = hint);
        else
        {
            Search.StopLocalSearch();
            LocalServerHint = Hint.Empty;
        }
    }

    partial void OnErrorTextChanged(string? value) =>
        ErrorHint = value is null ? Hint.Empty : new Hint(value, HintTone.Error);

    partial void OnCanExpandChanged(bool value)
    {
        if (!value) IsExpanded = false;
    }

    partial void OnIsExpandedChanged(bool value)
    {
        if (value) Search.RenderServerList();
        else
        {
            Search.Close();
            if (WantLocal) CancelLocal();
        }
    }

    private int _serverKindIndex = -1;
    public int ServerKindIndex
    {
        get => _serverKindIndex;
        set
        {
            if (SetProperty(ref _serverKindIndex, value)) OnServerKindChanged();
        }
    }

    private string _selectedLocalModel = "";
    public string SelectedLocalModel
    {
        get => _selectedLocalModel;
        set
        {
            if (!SetProperty(ref _selectedLocalModel, value)) return;
            if (!string.Equals(value, Settings.Server.Model, StringComparison.OrdinalIgnoreCase))
                dictation.ChooseLocalModel(value);
            RenderLocalModel();
        }
    }

    [RelayCommand]
    private void RetryServer() => dictation.RestartServer();

    public void Refresh()
    {
        var (state, text) = dictation.ServerSummary();
        ErrorText = state == ServerState.Error ? text : null;
        StatusText = state == ServerState.Error ? "서버 오류" : text;
        StatusState = state;
        RefreshServerCard();
    }

    /// <summary>
    /// 지금 연결 상태를 카드에 보여 준다. 설정·서버 상태가 바뀔 때마다 불린다.
    /// 유형 칸은 실제 설정을 따르되, "원격 서버"를 골라 페어링을 기다리는 동안은 그대로 두고 아직 이 PC에서 실행 중이라고 알린다.
    /// </summary>
    private void RefreshServerCard()
    {
        var s = Settings.Server;
        bool remote = dictation.IsRemote;
        bool off = ServerOff;
        if (remote) WantRemote = false; // 페어링이 끝나 실제로 원격이 됨
        // 받기로 해서 이 PC에서 돌거나, 묻는 사이 다른 원격 서버에 연결됨. 쓰던 원격 서버에서 "이 PC"를 고른 것은 받을지 묻는 동안 그대로 둔다
        if (WantLocal && (!remote && !off || remote && RemoteKey != _wantLocalFrom)) WantLocal = false;
        bool showRemote = !WantLocal && (remote || WantRemote);
        // 표시만 맞출 때는 사용자가 고른 것처럼 서버를 바꾸지 않는다.
        int index = WantLocal ? 0 : showRemote ? 1 : off ? -1 : 0;
        SetProperty(ref _serverKindIndex, index, nameof(ServerKindIndex));
        Description = ServerNotice
            ?? (WantLocal ? $"모델을 받으면 {dictation.Conventions.ThisDevice}에서 실행합니다"
                : remote ? $"{(string.IsNullOrWhiteSpace(s.Name) ? "원격 서버" : s.Name)} · {HostOf(s.Url!)} · {ConnectionText()}"
                : WantRemote ? (off ? "서버를 골라 페어링하면 연결됩니다" : $"페어링하면 바뀝니다 · 지금은 {dictation.Conventions.ThisDevice}에서 실행")
                : off ? $"아직 고르지 않았습니다 · {dictation.Conventions.ThisDevice} 또는 원격 서버"
                : $"{dictation.Conventions.ThisDevice}에서 모델을 실행합니다");
        // 이 PC면 펼칠 것이 없다 (▾를 숨기고 접는다 → 찾기도 멈춘다). 받을지 묻는 동안만 그 줄을 펼친다
        CanExpand = showRemote || WantLocal;
        PickerVisible = showRemote;
        // 원격 서버를 쓰거나 고르지 않은 동안에는 다시 띄울 이 PC의 서버가 없다
        RestartEnabled = !remote && !off;

        // 맨 위 카드: 받는 중이면 "그만 받기"
        DownloadVisible = !remote && dictation.IsDownloadingModel;
        if (_choiceDialog is not null || WantLocal) RenderLocalModel();

        Search.RefreshServerList();
    }

    /// <summary>
    /// 유형을 골랐을 때. "이 PC"는 바로 바꾸고, "원격 서버"는 아래에 서버 찾기를 펼친다 (페어링해야 실제로 바뀐다).
    /// </summary>
    private void OnServerKindChanged()
    {
        ServerNotice = null;
        if (ServerKindIndex == 1)
        {
            WantRemote = true;
            WantLocal = false;
            CanExpand = true;
            IsExpanded = true; // 고르자마자 서버 찾기를 펼치고, 전에 쓰던 서버에 다시 붙어 보거나 한 번 찾는다
            if (!dictation.IsRemote) Search.BeginRemote();
        }
        else
        {
            WantRemote = false;
            if (dictation.IsRemote || ServerOff) BeginLocal();
        }
        refreshModelLock(); // 모델 카드(페어링 전에는 고르지 못함)와 서버 카드를 함께
    }

    public static string HostOf(string url)
    {
        try
        {
            var uri = new Uri(url.Contains("://", StringComparison.Ordinal) ? url : "http://" + url);
            return uri.IsDefaultPort || uri.Port == ServerDiscovery.DefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}";
        }
        catch (UriFormatException)
        {
            return url;
        }
    }

    /// <summary>
    /// 고른 원격 서버와 실제로 연결됐는지. 저장된 서버와 같다는 것만으로 "연결됨"이라 하지 않는다
    /// (토큰이 풀렸거나 서버가 꺼졌어도 목록에는 보이므로).
    /// </summary>
    public string ConnectionText() => dictation.ServerSummary().State switch
    {
        ServerState.Ready => "연결됨",
        ServerState.Error => "연결 안 됨",
        _ => "연결하는 중",
    };

    // ---------------- 이 PC에서 (모델 받기) ----------------

    /// <summary>
    /// 유형 칸에서 "이 PC"를 골랐을 때. 모델이 다 있으면 바로 바꾸고, 없으면 크기를 보이고 받을지 묻는다
    /// (원격 서버를 쓰던 사람이 모르는 사이에 수 GB를 받지 않게).
    /// </summary>
    private async void BeginLocal()
    {
        _wantLocalFrom = dictation.IsRemote ? RemoteKey : null;
        WantLocal = true;
        CanExpand = true;
        IsExpanded = true;
        refreshModelLock();
        var model = await QueryLocalModelAsync();
        if (!WantLocal) return; // 그사이 취소했다
        if (model is { Ready: true }) ConfirmLocal();
    }

    /// <summary>"이 PC"를 고를 때 쓰던 원격 서버 (받을지 묻는 사이 다른 서버에 연결됐는지 보려고).</summary>
    private string? _wantLocalFrom;
    private string? RemoteKey => Settings.Server.Id ?? Settings.Server.Url;

    /// <summary>이 PC에서 서버를 띄운다 (모델이 없으면 받기 시작). 원격 서버 연결(토큰·ID)은 지운다.</summary>
    [RelayCommand]
    private void ConfirmLocal()
    {
        if (dictation.ServerLockReason() is { } reason)
        {
            ServerNotice = reason;
            refreshModelLock();
            return;
        }
        WantLocal = false;
        LocalModelKey = null; // 받기 시작하면 남은 양이 바뀐다
        dictation.UseServer(null, null, null, null);
    }

    [RelayCommand]
    private void CancelLocal()
    {
        WantLocal = false;
        refreshModelLock();
    }

    /// <summary>"그만 받기": 이 PC의 서버를 멈추고 고르기로 돌아간다. 받은 만큼은 남아 다음에 이어 받는다.</summary>
    [RelayCommand]
    private void StopDownload()
    {
        if (dictation.ServerLockReason() is { } reason)
        {
            dictation.ShowInfo("지금은 멈출 수 없음", reason);
            return;
        }
        LocalModelKey = null;
        dictation.StopLocal();
    }

    private string CurrentModelKey => $"{Settings.Server.Model}|{Settings.Server.Device}";

    private async Task<LocalModelStatus?> QueryLocalModelAsync()
    {
        if (LocalModelKey == CurrentModelKey) return LocalModel;
        if (QueryingModel) return null;
        QueryingModel = true;
        try
        {
            var key = CurrentModelKey;
            LocalModel = await _query(Settings.Server, null);
            LocalModelKey = key;
        }
        finally
        {
            QueryingModel = false;
        }
        refreshModelLock();
        return LocalModel;
    }

    private ServerChoiceViewModel? _choiceDialog;

    /// <summary>
    /// 원격 서버도 이 PC도 고르지 않았으면 "어디서 받아쓸까요?"를 띄운다 (처음 실행, 또는 고르지 않은 채 설정 창을 열 때).
    /// "그만 받기"처럼 이 창에서 고르기 전으로 돌아간 경우에는 띄우지 않는다 (서버 카드에서 고른다).
    /// </summary>
    public ServerChoice PromptServerChoice(IDialogs dialogs)
    {
        if (!ServerOff || WantRemote || WantLocal || _choiceDialog is not null) return ServerChoice.None;
        var dialog = _choiceDialog = new ServerChoiceViewModel(SettingsStore.RecommendedLocalModel(), dictation.Conventions);
        try
        {
            _ = Search.FindLocalAsync(hint => dialog.LocalServerHint = hint);
            _ = FillModelSizesAsync(dialog);
            dialogs.ShowServerChoice(dialog);
        }
        finally
        {
            Search.StopLocalSearch();
            _choiceDialog = null;
        }
        switch (dialog.Choice)
        {
            case ServerChoice.Local:
                dictation.ChooseLocalModel(dialog.Model ?? Settings.Server.Model);
                ConfirmLocal();
                break;
            case ServerChoice.Remote:
                ServerKindIndex = 1;
                break;
        }
        return dialog.Choice;
    }

    /// <summary>고르기 대화 상자의 모델 단계에 모델마다 받을 크기를 채운다.</summary>
    private async Task FillModelSizesAsync(ServerChoiceViewModel dialog)
    {
        (string Model, string What)[] models = [("2.0", "정확합니다. CPU가 넉넉한 데스크톱에"), ("nano", "가볍고 빠릅니다. 노트북에")];
        foreach (var (m, what) in models) dialog.SetModelText(m, $"{what} · 크기 확인 중");
        foreach (var (m, what) in models)
        {
            var status = await _query(Settings.Server, m);
            dialog.SetModelText(m, status is null ? what
                : status.Ready ? $"{what} · 이미 받아 둠, 바로 시작"
                : $"{what} · {status.DownloadBytes / 1e9:0.0}GB 받기");
        }
    }

    /// <summary>받기 확인 줄에 이 PC에 받을 크기를 보인다 (모르면 확인한다).</summary>
    private void RenderLocalModel()
    {
        if (LocalModelKey != CurrentModelKey) _ = QueryLocalModelAsync();
        var known = LocalModelKey == CurrentModelKey;
        var m = LocalModel;
        string model = Settings.Server.Model;
        string size = !known ? "크기 확인 중"
            : m is null ? "크기를 확인하지 못함"
            : $"{m.DownloadBytes / 1e9:0.0}GB";
        bool ready = known && m is { Ready: true };
        SetProperty(ref _selectedLocalModel, model, nameof(SelectedLocalModel));
        LocalConfirmText = ready
            ? $"모델 {model}이 이미 {dictation.Conventions.ThisDevice}에 있습니다."
            : $"{dictation.Conventions.ThisDevice}에서 받아쓰려면 모델 {model}을 받아야 합니다 ({size}). 받는 동안은 받아쓸 수 없습니다.";
        LocalConfirmLabel = ready ? "시작" : "받기";
    }

    public bool HandleEscape()
    {
        if (Pairing.PairPanelVisible)
        {
            Pairing.ClosePairing();
            return true;
        }
        if (WantLocal)
        {
            CancelLocal();
            return true;
        }
        // 원격을 골라 놓고 페어링 전이면 고르기를 취소하고 이 PC로 (실제 설정은 그대로였다)
        if (WantRemote)
        {
            WantRemote = false;
            refreshModelLock(); // 모델 카드(페어링 전에는 고르지 못함)와 서버 카드를 함께
            return true;
        }
        if (IsExpanded)
        {
            IsExpanded = false;
            return true;
        }
        return false;
    }
}
