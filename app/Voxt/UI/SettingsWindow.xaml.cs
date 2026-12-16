using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Voxt.Audio;
using Voxt.Input;
using Voxt.Server;

namespace Voxt.UI;

/// <summary>
/// 설정 창. 바꾸는 즉시 적용·저장한다 (트레이 메뉴와 같은 <see cref="SettingsService"/>를 쓴다).
/// 맨 위에 단축키와 마이크, 그 아래 자주 바꾸는 설정, 숫자로 조정하는 값은 접힌 "세부 조정", 문제 해결·받은 모델·버전은 접힌 "고급" 안에 둔다.
/// 서버 연결(같은 네트워크의 원격 서버 찾기·페어링)은 SettingsWindow.Server.cs. 서버 폴더·장치·시간 제한은 settings.json에서만.
/// </summary>
internal partial class SettingsWindow : Window
{
    private const string HoldTapHint = "누른 채 말하고 떼면 끝 · 짧게 눌렀다 떼면 다시 누를 때까지 받아쓰기";
    private const string NoHookHint = "단축키가 등록되지 않아 받아쓸 수 없습니다 · '다시 등록'을 눌러 보세요";

    private readonly SettingsService _service;
    private readonly DictationService _controller;
    private readonly Func<IHotkeySource?> _hook;
    private readonly Func<string?> _retryHook;
    private readonly Autostart _autostart;
    private readonly Action<bool> _setAutostart;
    private readonly Updater? _updater;

    /// <summary>열 때 고르지 않은 상태면 "어디서 받아쓸까요?"를 띄울지 (화면 미리보기는 끈다: 대화 상자는 화면에 뜬다).</summary>
    public bool PromptOnOpen { get; init; } = true;
    private readonly DispatcherTimer _captureTimeout = new() { Interval = TimeSpan.FromSeconds(10) };
    private readonly DispatcherTimer _hintReset = new() { Interval = TimeSpan.FromSeconds(6) };
    private readonly DispatcherTimer _micTestTimeout = new() { Interval = TimeSpan.FromSeconds(30) };
    private AudioRecorder? _micTest;
    private IReadOnlyList<AudioDevice> _activeMics = [];
    private bool _loading;
    private bool _capturing;

    private AppSettings Settings => _service.Current;

    /// <param name="hook">지금의 키보드 훅. 등록에 실패했으면 null.</param>
    /// <param name="retryHook">훅을 다시 건다. 성공하면 null, 실패하면 이유.</param>
    public SettingsWindow(SettingsService service, DictationService controller, Func<IHotkeySource?> hook, Func<string?> retryHook,
        Autostart autostart, Action<bool> setAutostart, Action openSettingsFile, Action restartServer, Action openLogs, BitmapSource? icon,
        Updater? updater = null, Action? applyUpdate = null, Action? checkUpdate = null)
    {
        _service = service;
        _updater = updater;
        _controller = controller;
        _hook = hook;
        _retryHook = retryHook;
        _autostart = autostart;
        _setAutostart = setAutostart;
        InitializeComponent();
        if (icon is not null) Icon = icon;
        // 종이 색: Windows 앱 테마(밝게·어둡게)를 따르고, 바뀌면 다시 칠한다
        ApplyPaper(Paper.SystemIsDark());
        MinimizeButton.Click += (_, _) => SystemCommands.MinimizeWindow(this);
        CloseButton.Click += (_, _) => SystemCommands.CloseWindow(this);
        // 제목 표시줄을 직접 그리면 최대화했을 때 창이 화면 밖으로 테두리 두께만큼 넘친다: 그만큼 안으로
        StateChanged += (_, _) => Frame.Margin = WindowState == WindowState.Maximized ? new Thickness(8) : new Thickness(0);
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        BuildMicTicks();
        // 처음 실행에 모델이 없으면 창이 그려진 뒤 "어디서 받아쓸까요?"를 띄운다
        ContentRendered += (_, _) =>
        {
            if (PromptOnOpen) Dispatcher.BeginInvoke(PromptServerChoice, System.Windows.Threading.DispatcherPriority.Background);
        };
        // 접힌 상태가 스크롤 없이 다 보이는 높이로 열되, 작은 화면에서는 화면 안에 들어오게
        Height = Math.Max(MinHeight, Math.Min(Height, SystemParameters.WorkArea.Height - 40));

        // 업데이트: 맨 위 카드의 알림 줄과 고급의 "버전" 줄이 같은 일을 한다
        UpdateButton.Click += (_, _) => applyUpdate?.Invoke();
        VersionButton.Click += (_, _) =>
        {
            if (_updater?.Phase is UpdatePhase.Available or UpdatePhase.Ready) applyUpdate?.Invoke();
            else checkUpdate?.Invoke();
        };
        RefreshUpdate();

        // 단축키
        RefreshHotkeyAvailability();
        HotkeyButton.Click += (_, _) => ToggleCapture();
        _captureTimeout.Tick += (_, _) =>
        {
            CancelCapture();
            ShowHotkeyHint("시간이 지나 입력을 취소했습니다.", error: true);
        };
        _hintReset.Tick += (_, _) =>
        {
            _hintReset.Stop();
            if (!_capturing) ShowDefaultHotkeyHint();
        };

        // 받아쓰기
        OnSegment(ModelSegments, OnModelChanged);
        ModelSegments.MouseEnter += (_, _) => RefreshModelLock();
        OnSegment(LanguageSegments, language => _controller.SetLanguage(language, announce: false));
        OnSegment(ModeSegments, mode => _controller.SetTranscriptMode(mode, announce: false));

        // 동작
        AutoPasteCheck.Click += (_, _) =>
        {
            bool on = AutoPasteCheck.IsChecked == true;
            _service.Set(["paste", "autoPaste"], on, s => s.Paste.AutoPaste = on);
        };
        RestoreCheck.Click += (_, _) =>
        {
            bool on = RestoreCheck.IsChecked == true;
            _service.Set(["paste", "restoreClipboard"], on, s => s.Paste.RestoreClipboard = on);
        };
        AutostartCheck.Click += (_, _) =>
        {
            _setAutostart(AutostartCheck.IsChecked == true);
            RefreshAutostart();
        };

        // 마이크
        MicCombo.DropDownOpened += (_, _) => RefreshMicrophones();
        MicCombo.SelectionChanged += (_, _) => OnMicrophoneChanged();
        MicTestButton.Checked += (_, _) =>
        {
            MicTestButton.Content = "중지";
            StartMicTest();
        };
        MicTestButton.Unchecked += (_, _) =>
        {
            MicTestButton.Content = "테스트";
            StopMicTest();
        };
        _micTestTimeout.Tick += (_, _) => StopMicTest();

        // 세부 조정
        OnStepper(HoldStepper, v => $"{v:0}ms", v => _controller.SetHoldThreshold((int)v));
        OnStepper(MaxStepper, v => $"{v:0}분", v =>
        {
            int seconds = (int)v * 60;
            _service.Set(["maxRecordingSeconds"], seconds, s => s.MaxRecordingSeconds = seconds);
        });
        OnStepper(MinStepper, v => $"{v:0.0}초", v =>
            _service.Set(["minRecordingSeconds"], v, s => s.MinRecordingSeconds = v));
        OnStepper(ShortStepper, v => v == 0 ? "끔" : $"{v:0.#}초", v =>
            _service.Set(["shortClipSeconds"], v, s => s.ShortClipSeconds = v));
        OnSegment(ShortLanguageSegments, language =>
            _service.Set(["shortClipLanguage"], language, s => s.ShortClipLanguage = language));
        OnStepper(RestoreStepper, v => $"{v:0}ms", v =>
        {
            int ms = (int)v;
            _service.Set(["paste", "restoreDelayMs"], ms, s => s.Paste.RestoreDelayMs = ms);
        });
        OpenFileButton.Click += (_, _) => openSettingsFile();
        RestartServerButton.Click += (_, _) =>
        {
            // 녹음 중에 다시 시작하면 그 녹음을 받아쓸 서버가 없다. 받아쓰는 중(멈췄을 때)은 이 단추가 쓰일 곳이라 막지 않는다
            if (_controller.IsRecording) _controller.ShowInfo("서버를 다시 시작하지 않음", "녹음을 마친 뒤 눌러 주세요");
            else restartServer();
        };
        OpenLogsButton.Click += (_, _) => openLogs();
        InitServerPicker();
        InitModelsCard();

        Activated += (_, _) =>
        {
            if (!_capturing) RefreshHotkeyAvailability();
            RefreshModelLock();
            RefreshAutostart();
        };
        Deactivated += (_, _) => CancelCapture();
        _service.Changed += OnSettingsChanged;

        RefreshMicrophones();
        RefreshValues();
    }

    // ---------------- 값 표시 ----------------

    private void OnSettingsChanged() => Dispatcher.BeginInvoke(() =>
    {
        RefreshValues();
        if (!MicContains(Settings.Microphone.Id) && AudioDeviceResolver.Resolve(Settings.Microphone, _activeMics) is null) RefreshMicrophones();
        else SelectMicrophone();
        if (_micTest is null) ShowMicStatus();
    });

    /// <summary>설정 값을 컨트롤에 보여 준다. 그 사이의 변경 이벤트는 무시한다.</summary>
    private void RefreshValues()
    {
        _loading = true;
        try
        {
            if (!_capturing) ShowKeys(_controller.Hotkey.Display.Split('+'));

            Select(ModelSegments, Settings.Server.Model);
            Select(LanguageSegments, Settings.Language);
            Select(ModeSegments, Settings.TranscriptMode);

            AutoPasteCheck.IsChecked = Settings.Paste.AutoPaste;
            RestoreCheck.IsChecked = Settings.Paste.RestoreClipboard;

            SetStepper(HoldStepper, Settings.HoldThresholdMs);
            SetStepper(MaxStepper, Math.Round(Settings.MaxRecordingSeconds / 60));
            SetStepper(MinStepper, Settings.MinRecordingSeconds);
            SetStepper(ShortStepper, Settings.ShortClipSeconds);
            Select(ShortLanguageSegments, Settings.ShortClipLanguage);
            SetStepper(RestoreStepper, Settings.Paste.RestoreDelayMs);
            RefreshDependentRows();
        }
        finally
        {
            _loading = false;
        }
        LanguageCard.Description = LanguageDescription();
        ModeCard.Description = Settings.TranscriptMode.ToLowerInvariant() switch
        {
            "clean" => "군더더기를 정리해 읽기 좋게 받아씁니다",
            "verbatim" => "말한 그대로 받아씁니다",
            _ => $"설정 파일의 값을 씁니다: {Settings.TranscriptMode}",
        };
        RefreshModelLock();
        RefreshAutostart();
    }

    /// <summary>
    /// 다른 설정 때문에 쓰이지 않는 줄은 흐리게 하고 설명에 그 이유를 쓴다. 값은 그대로 두어 다시 쓰이게 되면 원래대로.
    /// </summary>
    private void RefreshDependentRows()
    {
        // 바로 붙여넣기를 끄면 받아쓴 내용을 클립보드에 남겨 두므로 되돌리기는 쓰이지 않는다
        bool autoPaste = Settings.Paste.AutoPaste;
        bool restore = Settings.Paste.RestoreClipboard;
        SetRow(RestoreCard, autoPaste ? null
                : restore ? "바로 붙여넣기를 켜야 쓰입니다 · 켜면 다시 되돌립니다" : "바로 붙여넣기를 켜야 쓸 수 있습니다",
            "붙여넣은 뒤 받아쓰기 전에 복사해 둔 내용으로 돌려놓습니다");
        SetRow(RestoreDelayCard, !autoPaste ? "바로 붙여넣기를 켜야 쓰입니다" : !restore ? "원래 클립보드 되돌리기를 켜야 쓰입니다" : null,
            "원래 클립보드 내용이 대신 붙여넣어지면 늘리세요");

        // 짧은 녹음 설정은 언어가 '자동'일 때만, 언어는 기준이 '끔'이 아니고 최소 녹음 길이보다 길 때만 쓰인다
        bool auto = string.Equals(Settings.Language, "auto", StringComparison.OrdinalIgnoreCase);
        double shortClip = Settings.ShortClipSeconds;
        SetRow(ShortCard, auto ? null : "언어가 '자동'일 때만 쓰입니다",
            "언어가 '자동'일 때 이보다 짧으면 아래 언어로 받아씁니다");
        SetRow(ShortLanguageCard,
            !auto ? "언어가 '자동'일 때만 쓰입니다"
            : shortClip <= 0 ? "짧은 녹음 기준이 '끔'이라 쓰이지 않습니다"
            : shortClip <= Settings.MinRecordingSeconds ? "짧은 녹음 기준이 최소 녹음 길이보다 짧아 쓰이지 않습니다"
            : null,
            "");
    }

    /// <param name="disabledReason">쓰이지 않는 이유. null이면 쓰인다.</param>
    private static void SetRow(SettingCard row, string? disabledReason, string description)
    {
        row.IsEnabled = disabledReason is null;
        row.Opacity = disabledReason is null ? 1 : 0.5;
        row.Description = disabledReason ?? description;
    }

    private string LanguageDescription() => Settings.Language.ToLowerInvariant() switch
    {
        "auto" when Settings.ShortClipSeconds > 0 =>
            $"알아서 감지합니다 · {Settings.ShortClipSeconds:0.#}초 미만은 {DisplayNames.LanguageName(Settings.ShortClipLanguage)}로",
        "auto" => "말한 언어를 알아서 감지합니다",
        "ko" => "항상 한국어로 받아씁니다",
        "en" => "항상 영어로 받아씁니다",
        _ => $"설정 파일의 값을 씁니다: {Settings.Language}",
    };

    /// <summary>값이 바뀌면 표시 글자를 갱신하고, 사용자가 바꾼 것이면 적용한다.</summary>
    private void OnStepper(Stepper stepper, Func<double, string> format, Action<double> apply)
    {
        stepper.Text = format(stepper.Value);
        stepper.ValueChanged += (_, e) =>
        {
            stepper.Text = format(e.NewValue);
            if (!_loading) apply(e.NewValue);
        };
    }

    private static void SetStepper(Stepper stepper, double value) =>
        stepper.Value = Math.Clamp(value, stepper.Minimum, stepper.Maximum);

    /// <summary>선택지 묶음에서 사용자가 고르면 적용한다 (키보드 조작은 <see cref="Segments"/>).</summary>
    private void OnSegment(Panel segments, Action<string> apply) => Segments.Wire(segments, apply, () => _loading);

    private static void Select(Panel segments, string current) => Segments.Select(segments, current);

    // ---------------- 모델·서버 상태·자동 실행 ----------------

    /// <summary>원격 서버에 바꾸라고 보낸 모델 (서버가 준비될 때까지 모델 칸에 이것을 고른 채로 둔다).</summary>
    private string? _remoteModelRequested;
    private string? _modelNotice;

    private void OnModelChanged(string model)
    {
        if (_controller.IsRemote)
        {
            SetRemoteModel(model);
            return;
        }
        if (string.Equals(model, Settings.Server.Model, StringComparison.OrdinalIgnoreCase)) return;
        if (_controller.ModelLockReason() is not null)
        {
            RefreshValues(); // 원래 값으로 되돌리고 이유를 보여 준다
            return;
        }
        _controller.SwitchModel(model);
    }

    /// <summary>원격 서버의 모델을 바꾼다: 그 서버를 쓰는 모든 PC에 적용되고, 서버가 받고 불러오는 동안은 받아쓸 수 없다.</summary>
    private async void SetRemoteModel(string model)
    {
        var current = _remoteModelRequested ?? _controller.ServerModelAlias;
        if (string.Equals(model, current, StringComparison.OrdinalIgnoreCase)) return;
        if (_controller.ModelLockReason() is { } reason)
        {
            _modelNotice = reason;
            RefreshModelLock();
            return;
        }
        _remoteModelRequested = model;
        _modelNotice = $"서버에 {model}로 바꾸라고 보내는 중…";
        RefreshModelLock();
        try
        {
            await _controller.SetRemoteModelAsync(model, CancellationToken.None);
            _modelNotice = null;
        }
        catch (Exception ex)
        {
            Log.Warn($"원격 서버의 모델을 바꾸지 못함: {ex.Message}");
            _remoteModelRequested = null;
            _modelNotice = ex is ServerRejectedException rejected ? WithoutStatus(rejected.Message) : $"바꾸지 못했습니다: {TranscriptionClient.DescribeError(ex)}";
        }
        RefreshModelLock();
    }

    /// <summary>모델을 바꿀 수 있는지와 서버 상태(로딩 중 등)를 보여 준다. 서버 상태가 바뀔 때도 불린다.</summary>
    public void RefreshModelLock()
    {
        // 원격 서버면 모델은 서버 쪽 설정을 따르므로, 이 PC의 선택지 대신 서버가 실제로 쓰는 모델을 보여 준다
        // "원격 서버"를 골라 페어링을 기다리는 동안도 같다: 실제로는 아직 이 PC의 모델이 돌지만, 여기서 바꾸면
        // 원격 서버의 모델을 바꾸는 것처럼 보이고 곧 쓰지 않을 로컬 서버만 다시 시작하므로 고르지 못하게 한다
        bool remote = _controller.IsRemote;
        bool pending = !remote && _wantRemote;
        // 원격 서버의 모델: 서버가 쓰는 모델을 고른 채로 보이고, 바꾸면 서버에 보낸다 (그 서버를 쓰는 모든 PC에 적용)
        var alias = remote ? _controller.ServerModelAlias : null;
        if (alias is not null && (_remoteModelRequested is null || string.Equals(alias, _remoteModelRequested, StringComparison.OrdinalIgnoreCase)))
            _remoteModelRequested = null; // 서버가 바꾼 모델로 준비됐다
        var shown = _remoteModelRequested ?? alias;
        bool segments = !pending && (!remote || shown is not null);
        ModelSegments.Visibility = segments ? Visibility.Visible : Visibility.Collapsed;
        ModelRemote.Visibility = segments ? Visibility.Collapsed : Visibility.Visible;
        if (remote || pending)
        {
            if (segments)
            {
                bool wasLoading = _loading;
                _loading = true; // 고른 표시만 바꾼다 (다시 보내지 않게)
                Select(ModelSegments, shown!);
                _loading = wasLoading;
                ModelSegments.IsEnabled = _controller.ModelLockReason() is null;
            }
            else
            {
                var name = remote ? _controller.ServerModelName : null;
                ModelRemote.Text = name ?? (pending ? "연결 전" : "확인 중");
                AutomationProperties.SetName(ModelRemote, $"모델: {ModelRemote.Text}");
                ModelRemote.SetResourceReference(ForegroundProperty, name is null ? "InkFaint" : "Ink");
            }
            ModelCard.Description = _modelNotice
                ?? (pending ? "원격 서버에 연결되면 그 서버의 모델을 씁니다"
                    : _remoteModelRequested is not null ? $"서버가 {_remoteModelRequested}을 준비하는 중입니다 (처음이면 받는 동안 받아쓸 수 없음)"
                    : "이 서버를 쓰는 모든 PC에 적용됩니다. 바꾸면 서버가 모델을 받아 다시 불러옵니다");
        }
        else
        {
            var reason = _controller.ModelLockReason();
            ModelSegments.IsEnabled = reason is null;
            ModelCard.Description = reason ?? Settings.Server.Model.ToLowerInvariant() switch
            {
                "2.0" => "정확합니다. 이 PC의 CPU가 넉넉하면 이쪽",
                "nano" => "가볍고 빠릅니다. 노트북이면 이쪽",
                _ => $"설정 파일의 값을 씁니다: {Settings.Server.Model}",
            };
        }

        var (state, text) = _controller.ServerSummary();
        // 오류 문장은 길어 상태 줄에서 잘리므로, 상태 줄은 짧게 두고 원인은 아래 줄에 다 보인다
        if (state == ServerState.Error)
        {
            if (ServerErrorHint.Tag as string != text) SetHint(ServerErrorHint, text, HintTone.Error);
            ServerErrorHint.Tag = text;
            ServerErrorRow.Visibility = Visibility.Visible;
            text = "서버 오류";
        }
        else if (ServerErrorHint.Tag is not null)
        {
            SetHint(ServerErrorHint, "", HintTone.Normal, announce: false);
            ServerErrorHint.Tag = null;
            ServerErrorRow.Visibility = Visibility.Collapsed;
        }
        ServerStatus.Text = text;
        AutomationProperties.SetName(ServerStatusLine, $"서버 상태: {text}");
        ServerDot.SetResourceReference(Shape.FillProperty, state switch
        {
            ServerState.Ready => "SystemFillColorSuccessBrush",
            ServerState.Error => "Danger",
            _ => "SystemFillColorCautionBrush",
        });
        if (state == ServerState.Error) ServerStatus.SetResourceReference(ForegroundProperty, "Danger");
        else ServerStatus.ClearValue(ForegroundProperty);
        RefreshServerCard();
    }

    /// <summary>새 버전 상태를 보인다 (App이 <see cref="Updater.Changed"/> 때 부른다).</summary>
    public void RefreshUpdate()
    {
        var u = _updater;
        var phase = u?.Phase ?? UpdatePhase.Unavailable;
        string current = u?.CurrentVersion ?? typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3) ?? "?";

        // 맨 위 카드: 새 버전이 있을 때만
        bool notice = phase is UpdatePhase.Available or UpdatePhase.Downloading or UpdatePhase.Ready || phase == UpdatePhase.Failed && u?.NewVersion is not null;
        UpdateNotice.Visibility = notice ? Visibility.Visible : Visibility.Collapsed;
        UpdateNoticeText.Text = phase switch
        {
            UpdatePhase.Downloading => $"새 버전 {u!.NewVersion}을 받는 중 ({u.Percent}%)",
            UpdatePhase.Ready => $"새 버전 {u!.NewVersion}을 받았습니다 · 누르면 다시 시작합니다",
            UpdatePhase.Failed => $"{u!.Error} · 다시 눌러 보세요",
            _ => $"새 버전 {u?.NewVersion}이 나왔습니다 (지금 {current})",
        };
        UpdateButton.Content = phase == UpdatePhase.Ready ? "다시 시작" : "업데이트";
        UpdateButton.IsEnabled = phase != UpdatePhase.Downloading;

        // 고급의 버전 줄
        VersionCard.Description = phase switch
        {
            UpdatePhase.Unavailable => $"voxt {current} · 설치 파일로 설치하지 않아 업데이트를 확인하지 않습니다",
            UpdatePhase.Checking => $"voxt {current} · 확인하는 중",
            UpdatePhase.UpToDate => $"voxt {current} · 최신 버전입니다",
            UpdatePhase.Available => $"voxt {current} · 새 버전 {u!.NewVersion}",
            UpdatePhase.Downloading => $"voxt {current} · {u!.NewVersion} 받는 중 ({u.Percent}%)",
            UpdatePhase.Ready => $"voxt {current} · {u!.NewVersion}을 받아 둠",
            UpdatePhase.Failed => $"voxt {current} · {u!.Error}",
            _ => $"voxt {current}",
        };
        VersionButton.Content = phase switch
        {
            UpdatePhase.Available or UpdatePhase.Downloading => "업데이트",
            UpdatePhase.Ready => "다시 시작",
            _ => "업데이트 확인",
        };
        VersionButton.IsEnabled = phase is not (UpdatePhase.Unavailable or UpdatePhase.Checking or UpdatePhase.Downloading);
    }

    private void RefreshAutostart()
    {
        AutostartState state;
        try
        {
            state = _autostart.GetState();
        }
        catch (Exception ex)
        {
            AutostartCard.Description = $"자동 실행 상태를 읽지 못함: {ex.Message}";
            return;
        }
        AutostartCheck.IsChecked = state == AutostartState.On;
        AutostartCard.Description = state switch
        {
            AutostartState.OtherPath => "다른 위치의 voxt가 등록돼 있습니다. 켜면 지금 실행 중인 voxt로 바꿉니다",
            AutostartState.DisabledInTaskManager => "작업 관리자의 시작 앱에서 꺼져 있습니다. 켜면 다시 켭니다",
            _ => "로그인하면 트레이에서 바로 대기합니다",
        };
    }

    // ---------------- 단축키 입력 ----------------

    /// <summary>단축키를 키캡 모양으로 보여 준다. 입력 중(<paramref name="live"/>)에는 강조색 테두리, 아직 누른 키가 없으면 안내 문구.</summary>
    private void ShowKeys(IReadOnlyList<string> names, bool live = false)
    {
        HotkeyKeys.Children.Clear();
        if (names.Count == 0)
        {
            HotkeyKeys.Children.Add(new TextBlock { Text = "새 조합을 누르세요", Style = Res("KeyPrompt") });
            return;
        }
        for (int i = 0; i < names.Count; i++)
        {
            if (i > 0) HotkeyKeys.Children.Add(new TextBlock { Text = "+", Style = Res("KeyPlus") });
            var cap = new Border
            {
                Style = Res("Keycap"),
                Child = new TextBlock { Text = names[i].Trim(), Style = Res("KeycapText") },
            };
            if (live) cap.SetResourceReference(Border.BorderBrushProperty, "AccentFillColorDefaultBrush");
            HotkeyKeys.Children.Add(cap);
        }
    }

    private Style Res(string key) => (Style)FindResource(key);

    private void SetCapturingLook(bool capturing)
    {
        Hero.SetResourceReference(Border.BorderBrushProperty, capturing ? "AccentFillColorDefaultBrush" : "CardStrokeColorDefaultBrush");
        HotkeyButton.Content = capturing ? "취소" : _hook() is null ? "다시 등록" : "바꾸기";
    }

    /// <summary>
    /// 단축키가 실제로 등록돼 있는지 보여 준다. 키보드 훅 설치에 실패했으면 키캡을 흐리게 하고
    /// 그 사실을 계속 알리며, "바꾸기" 대신 "다시 등록"을 둔다 (시작할 때의 오류 알림을 놓쳤어도 알 수 있게).
    /// </summary>
    private void RefreshHotkeyAvailability()
    {
        HotkeyKeys.Opacity = _hook() is null ? 0.4 : 1;
        SetCapturingLook(false);
        if (!_hintReset.IsEnabled) ShowDefaultHotkeyHint();
    }

    private void ShowDefaultHotkeyHint()
    {
        if (_hook() is null) ShowHotkeyHint(NoHookHint, error: true, transient: false);
        else ShowHotkeyHint(HoldTapHint, transient: false);
    }

    private void RetryHook()
    {
        var error = _retryHook();
        RefreshHotkeyAvailability();
        if (error is null) ShowHotkeyHint("단축키를 다시 등록했습니다. 이제 받아쓰기를 시작할 수 있습니다.");
        else ShowHotkeyHint($"다시 등록하지 못했습니다 ({error.TrimEnd('.', ' ')}). 계속되면 voxt를 다시 시작해 보세요.", error: true);
    }

    private void ToggleCapture()
    {
        if (_capturing)
        {
            CancelCapture();
            ShowHotkeyHint("취소했습니다.");
            return;
        }
        if (_hook() is not { } hook)
        {
            RetryHook();
            return;
        }
        // 녹음 중에는 바꾸지 않는다 (끝내는 조합이 바뀌면 안 되고, 입력하는 동안 키보드를 가로채 녹음을 끝낼 수 없다)
        if (_controller.ServerLockReason() is not null)
        {
            ShowHotkeyHint("받아쓰는 중에는 바꿀 수 없습니다. 끝난 뒤 다시 눌러 주세요.", error: true);
            return;
        }
        _capturing = true;
        SetCapturingLook(true);
        ShowKeys([]);
        ShowHotkeyHint("보조키 두 개(Ctrl+Win 등)나 보조키+키 하나(Alt+Caps Lock 등)를 누르고 떼세요 · Esc 취소", transient: false);
        _captureTimeout.Start();
        hook.BeginCapture(
            keys => Dispatcher.BeginInvoke(() =>
            {
                if (_capturing) ShowKeys([.. Hotkey.NamesFor(keys).Select(Hotkey.DisplayName)], live: true);
            }),
            keys => Dispatcher.BeginInvoke(() => OnCaptureDone(keys)));
    }

    private void OnCaptureDone(IReadOnlyList<int>? keys)
    {
        if (!_capturing) return; // 이미 창에서 취소함
        EndCapture();
        if (keys is null || keys.Count == 0)
        {
            ShowHotkeyHint("취소했습니다.");
            return;
        }
        var names = Hotkey.NamesFor(keys);
        if (_controller.TrySetHotkey(names, out var error))
        {
            ShowKeys(_controller.Hotkey.Display.Split('+'));
            ShowHotkeyHint("바꿨습니다. 지금부터 이 조합으로 받아쓰기를 시작합니다.");
        }
        else
        {
            ShowHotkeyHint($"{string.Join(" + ", names.Select(Hotkey.DisplayName))}: {error}", error: true);
        }
    }

    private void CancelCapture()
    {
        if (!_capturing) return;
        EndCapture();
        _hook()?.CancelCapture();
    }

    private void EndCapture()
    {
        _capturing = false;
        _captureTimeout.Stop();
        SetCapturingLook(false);
        ShowKeys(_controller.Hotkey.Display.Split('+'));
    }

    /// <param name="transient">true면 잠시 뒤 기본 안내(누르는 방식)로 돌아간다.</param>
    private void ShowHotkeyHint(string text, bool error = false, bool transient = true)
    {
        SetHint(HotkeyHint, text, error ? HintTone.Error : HintTone.Normal);
        _hintReset.Stop();
        if (transient) _hintReset.Start();
    }

    // ---------------- 마이크 ----------------

    private bool MicContains(string? id) =>
        MicCombo.Items.OfType<ComboBoxItem>().Any(i => (i.Tag as AudioDevice)?.Id == id || (i.Tag is null && id is null));

    /// <summary>장치 목록을 다시 읽는다 (창을 열 때, 목록을 펼칠 때).</summary>
    private void RefreshMicrophones()
    {
        _loading = true;
        try
        {
            var devices = _activeMics = _controller.SafeListMicrophones();
            string? defaultName = null;
            try
            {
                defaultName = AudioDevices.GetDefaultCapture()?.Name;
            }
            catch (Exception)
            {
                // 기본 장치 이름은 표시용
            }
            MicCombo.Items.Clear();
            MicCombo.Items.Add(new ComboBoxItem
            {
                Content = defaultName is null ? "Windows 기본 마이크" : $"Windows 기본 마이크 (지금: {defaultName})",
                Tag = null,
            });
            foreach (var device in devices) MicCombo.Items.Add(new ComboBoxItem { Content = device.Name, Tag = device });
            var chosen = Settings.Microphone;
            if (chosen.Id is not null && AudioDeviceResolver.Resolve(chosen, devices) is null)
            {
                // 연결이 끊긴 장치는 그대로 선택해 두되 표시만 한다 (녹음은 기본 장치로, 아래 안내에 적는다)
                MicCombo.Items.Add(new ComboBoxItem
                {
                    Content = $"{chosen.Name ?? chosen.Id} (연결 안 됨)",
                    Tag = new AudioDevice(chosen.Id, chosen.Name ?? chosen.Id),
                });
            }
            SelectMicrophone();
            if (_micTest is null) ShowMicStatus();
        }
        finally
        {
            _loading = false;
        }
    }

    private void SelectMicrophone()
    {
        bool wasLoading = _loading;
        _loading = true;
        try
        {
            // 녹음기와 같은 규칙으로 고른다: USB 포트를 바꿔 ID만 달라진 장치는 같은 이름의 장치로 보인다
            var id = AudioDeviceResolver.Resolve(Settings.Microphone, _activeMics)?.Id ?? Settings.Microphone.Id;
            MicCombo.SelectedItem = MicCombo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(i => id is null ? i.Tag is null : (i.Tag as AudioDevice)?.Id == id);
        }
        finally
        {
            _loading = wasLoading;
        }
    }

    private void OnMicrophoneChanged()
    {
        if (_loading || MicCombo.SelectedItem is not ComboBoxItem item) return;
        var device = item.Tag as AudioDevice;
        if (device?.Id == Settings.Microphone.Id) return;
        _controller.SetMicrophone(device, announce: false);
        if (_micTest is not null) StartMicTest(); // 새 장치로 다시 테스트
    }

    /// <summary>
    /// 테스트 중이 아닐 때의 마이크 안내. 고른 마이크가 없어 기본 마이크로 녹음하게 되면 그렇게 알린다
    /// (녹음기의 <see cref="AudioDevices.Open"/>과 같은 규칙으로 판단한다).
    /// </summary>
    private void ShowMicStatus()
    {
        var chosen = Settings.Microphone;
        bool fallback = chosen.Id is not null && AudioDeviceResolver.Resolve(chosen, _activeMics) is null;
        ShowMicHint(fallback ? $"고른 마이크({chosen.Name ?? "알 수 없는 장치"})가 연결돼 있지 않아 기본 마이크로 녹음합니다" : "",
            warning: fallback);
    }

    private void ShowMicHint(string text, bool warning = false) => SetHint(MicHint, text, warning ? HintTone.Warning : HintTone.Normal);

    private enum HintTone { Normal, Warning, Error }

    /// <summary>
    /// 안내 줄에 글을 쓴다. 경고·오류는 색만이 아니라 앞에 아이콘을 붙여 구분한다
    /// (빨강은 고른 것·녹음에도 쓰이므로 색만으로는 오류인지 알기 어렵다).
    /// </summary>
    /// <param name="announce">false면 스크린리더에 알리지 않는다 (몇 초마다 바뀌는 검색 상태처럼 시끄러운 것).</param>
    private void SetHint(TextBlock hint, string text, HintTone tone, bool announce = true)
    {
        if (tone == HintTone.Normal || text.Length == 0)
        {
            hint.Text = text;
            hint.ClearValue(ForegroundProperty); // 스타일의 테마 색으로
            hint.ClearValue(VisibilityProperty); // 비면 숨기는 Caption 스타일에 맡긴다
            AnnounceHint(hint, text, tone, announce);
            return;
        }
        hint.SetResourceReference(ForegroundProperty, tone == HintTone.Error ? "Danger" : "InkAmber");
        hint.Inlines.Clear();
        hint.Inlines.Add(new System.Windows.Documents.Run(tone == HintTone.Error ? "\uE783" : "\uE7BA")
        {
            FontFamily = (System.Windows.Media.FontFamily)FindResource("Icons"),
            BaselineAlignment = BaselineAlignment.Center,
        });
        hint.Inlines.Add(new System.Windows.Documents.Run("  " + text));
        // Inlines로 채우면 Text 속성은 비어 있는 채라 Caption 스타일이 숨겨 버리므로 직접 보이게 한다
        hint.Visibility = Visibility.Visible;
        AnnounceHint(hint, text, tone, announce);
    }

    /// <summary>안내가 바뀌면 스크린리더가 읽게 한다 (안내 줄은 XAML에서 LiveSetting=Polite). 오류·경고는 그렇다고 앞에 붙인다.</summary>
    private static void AnnounceHint(TextBlock hint, string text, HintTone tone, bool raise)
    {
        AutomationProperties.SetName(hint, tone switch
        {
            HintTone.Error => $"오류: {text}",
            HintTone.Warning => $"주의: {text}",
            _ => text,
        });
        if (raise && text.Length > 0)
            UIElementAutomationPeer.CreatePeerForElement(hint)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private const int MicTickCount = 48;

    /// <summary>자의 눈금: 5칸마다 긴 눈금. 소리가 큰 만큼 왼쪽부터 빨간 잉크로 칠한다.</summary>
    private void BuildMicTicks()
    {
        for (int i = 0; i < MicTickCount; i++)
        {
            var tick = new Rectangle
            {
                Width = 2,
                Height = i % 5 == 0 ? 14 : 8,
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Center,
                RadiusX = 1,
                RadiusY = 1,
            };
            tick.SetResourceReference(Shape.FillProperty, "Tick");
            MicTicks.Children.Add(tick);
        }
    }

    private int _litTicks;

    private void SetMicLevel(double level)
    {
        int lit = (int)Math.Round(Math.Clamp(level, 0, 1) * MicTickCount);
        if (lit == _litTicks) return;
        for (int i = Math.Min(lit, _litTicks); i < Math.Max(lit, _litTicks); i++)
            ((Rectangle)MicTicks.Children[i]).SetResourceReference(Shape.FillProperty, i < lit ? "Ribbon" : "Tick");
        _litTicks = lit;
    }

    /// <summary>켬/끔 칸을 누르면 체크를 긋거나 지우고 칸을 살짝 튀게 한다. 끝나면 템플릿 트리거 값으로 돌아간다.</summary>
    private void OnSwitchClick(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box || box.Template.FindName("Check", box) is not System.Windows.Shapes.Path check
            || box.Template.FindName("Box", box) is not Border square)
            return;
        // 템플릿에서 만든 변환은 고정돼 있어 움직일 수 없으므로 처음 한 번 새것으로 바꾼다
        if (square.RenderTransform is not System.Windows.Media.ScaleTransform { IsFrozen: false } scale)
            square.RenderTransform = scale = new System.Windows.Media.ScaleTransform();
        bool on = box.IsChecked == true;
        var stroke = new System.Windows.Media.Animation.DoubleAnimation(on ? 11 : 0, on ? 0 : 11, TimeSpan.FromSeconds(on ? 0.26 : 0.14))
        {
            EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut },
            FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop,
        };
        check.BeginAnimation(Shape.StrokeDashOffsetProperty, stroke);
        // 끌 때는 트리거가 곧바로 투명하게 하므로, 지우는 동안만 보이게 붙잡아 둔다
        check.BeginAnimation(OpacityProperty, on ? null
            : new System.Windows.Media.Animation.DoubleAnimation(1, 1, stroke.Duration) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop });
        var pop = new System.Windows.Media.Animation.DoubleAnimation(on ? 0.82 : 0.88, 1, TimeSpan.FromSeconds(0.22))
        {
            EasingFunction = new System.Windows.Media.Animation.BackEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut, Amplitude = 0.6 },
            FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop,
        };
        scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, pop);
        scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, pop);
    }

    /// <summary>종이 색을 입힌다. 미리보기 도구가 테마를 정해 부르기도 한다.</summary>
    internal void ApplyPaper(bool dark)
    {
        Paper.Apply(Resources, dark);
        ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light; // 스크롤 막대·펼친 목록 같은 기본 컨트롤도 맞춘다
    }

    private void OnUserPreferenceChanged(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        if (e.Category is Microsoft.Win32.UserPreferenceCategory.General or Microsoft.Win32.UserPreferenceCategory.Color)
            Dispatcher.BeginInvoke(() => ApplyPaper(Paper.SystemIsDark()));
    }

    private void StartMicTest()
    {
        StopMicTest(uncheck: false);
        var recorder = new AudioRecorder(keepSamples: false);
        recorder.Level += level => Dispatcher.BeginInvoke(() =>
        {
            if (_micTest == recorder) SetMicLevel(level);
        });
        recorder.Failed += message => Dispatcher.BeginInvoke(() =>
        {
            if (_micTest != recorder) return;
            StopMicTest();
            ShowMicHint(message, warning: true);
        });
        try
        {
            recorder.Start(Settings.Microphone);
        }
        catch (RecorderException ex)
        {
            recorder.Dispose();
            ShowMicHint(ex.Message, warning: true);
            SetMicTestChecked(false);
            return;
        }
        _micTest = recorder;
        ShowMicHint(recorder.FellBackToDefault
            ? $"고른 마이크가 없어 기본 마이크({recorder.DeviceName})로 테스트 중 · 30초 뒤 자동으로 꺼집니다"
            : $"{recorder.DeviceName}에 대고 말해 보세요 · 30초 뒤 자동으로 꺼집니다", warning: recorder.FellBackToDefault);
        _micTestTimeout.Stop();
        _micTestTimeout.Start();
    }

    private void StopMicTest() => StopMicTest(uncheck: true);

    private void StopMicTest(bool uncheck)
    {
        _micTestTimeout.Stop();
        var recorder = _micTest;
        _micTest = null;
        if (recorder is not null)
        {
            recorder.Cancel();
            recorder.Dispose();
            ShowMicStatus();
        }
        SetMicLevel(0);
        if (uncheck) SetMicTestChecked(false);
    }

    private void SetMicTestChecked(bool value)
    {
        if (MicTestButton.IsChecked == value) return;
        bool wasLoading = _loading;
        _loading = true;
        try
        {
            MicTestButton.IsChecked = value; // Unchecked 이벤트가 다시 StopMicTest를 부르지만 이미 멈춘 상태라 아무 일 없음
        }
        finally
        {
            _loading = wasLoading;
        }
    }

    // ---------------- 창 ----------------

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // 저장 버튼 없이 바로 적용되므로 Esc로 닫는다 (단축키 입력 중의 Esc는 키보드 훅이 가로챈다)
        if (!e.Handled && e.Key == Key.Escape && !_capturing)
        {
            e.Handled = true;
            if (!HandleServerEscape()) Close();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; // 정적 이벤트라 떼지 않으면 창이 남는다
        _service.Changed -= OnSettingsChanged;
        CancelCapture();
        StopMicTest(uncheck: false);
        StopServerPicker();
        _hintReset.Stop();
        _service.Flush();
        base.OnClosed(e);
    }
}
