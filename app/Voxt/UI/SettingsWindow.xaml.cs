using System.Windows;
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
/// 맨 위에 단축키와 마이크, 그 아래 자주 바꾸는 설정, 숫자로 조정하는 값은 접힌 "세부 조정" 안에 둔다.
/// 서버 연결(같은 네트워크의 원격 서버 찾기·페어링)은 SettingsWindow.Server.cs. 서버 폴더·장치·시간 제한은 settings.json에서만.
/// </summary>
internal partial class SettingsWindow : Window
{
    private const string HoldTapHint = "누른 채 말하고 떼면 끝 · 짧게 눌렀다 떼면 다시 누를 때까지 받아쓰기";

    private readonly SettingsService _service;
    private readonly DictationController _controller;
    private readonly KeyboardHook? _hook;
    private readonly Autostart _autostart;
    private readonly Action<bool> _setAutostart;
    private readonly DispatcherTimer _captureTimeout = new() { Interval = TimeSpan.FromSeconds(10) };
    private readonly DispatcherTimer _hintReset = new() { Interval = TimeSpan.FromSeconds(6) };
    private readonly DispatcherTimer _micTestTimeout = new() { Interval = TimeSpan.FromSeconds(30) };
    private AudioRecorder? _micTest;
    private bool _loading;
    private bool _capturing;

    private AppSettings Settings => _service.Current;

    public SettingsWindow(SettingsService service, DictationController controller, KeyboardHook? hook, Autostart autostart,
        Action<bool> setAutostart, Action openSettingsFile, BitmapSource? icon)
    {
        _service = service;
        _controller = controller;
        _hook = hook;
        _autostart = autostart;
        _setAutostart = setAutostart;
        InitializeComponent();
        if (icon is not null) Icon = icon;
        // 종이 색: Windows 앱 테마(밝게·어둡게)를 따르고, 바뀌면 다시 칠한다
        ApplyPaper(Paper.SystemIsDark());
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        BuildMicTicks();
        // 접힌 상태가 스크롤 없이 다 보이는 높이로 열되, 작은 화면에서는 화면 안에 들어오게
        Height = Math.Max(MinHeight, Math.Min(Height, SystemParameters.WorkArea.Height - 40));

        // 단축키
        HotkeyHint.Text = HoldTapHint;
        HotkeyButton.Click += (_, _) => ToggleCapture();
        _captureTimeout.Tick += (_, _) =>
        {
            CancelCapture();
            ShowHotkeyHint("시간이 지나 입력을 취소했습니다.", error: true);
        };
        _hintReset.Tick += (_, _) =>
        {
            _hintReset.Stop();
            if (!_capturing) ShowHotkeyHint(HoldTapHint, transient: false);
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
        InitServerPicker();

        Activated += (_, _) =>
        {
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
        if (!MicContains(Settings.Microphone.Id)) RefreshMicrophones();
        else SelectMicrophone();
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
            // 바로 붙여넣기를 끄면 받아쓴 내용을 클립보드에 남겨 두므로 되돌리기는 쓰이지 않는다 (값은 그대로 둔다)
            bool autoPaste = Settings.Paste.AutoPaste;
            RestoreCard.IsEnabled = autoPaste;
            RestoreCard.Opacity = autoPaste ? 1 : 0.5;
            RestoreCard.Description = autoPaste
                ? "붙여넣은 뒤 받아쓰기 전에 복사해 둔 내용으로 돌려놓습니다"
                : "바로 붙여넣기를 켜야 쓸 수 있습니다";
            RestoreStepper.IsEnabled = autoPaste && Settings.Paste.RestoreClipboard;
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

    private string LanguageDescription() => Settings.Language.ToLowerInvariant() switch
    {
        "auto" when Settings.ShortClipSeconds > 0 =>
            $"알아서 감지합니다 · {Settings.ShortClipSeconds:0.#}초 미만은 {TrayIcon.LanguageName(Settings.ShortClipLanguage)}로",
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

    /// <summary>선택지 묶음(라디오 버튼)에서 사용자가 고르면 적용한다.</summary>
    private void OnSegment(Panel segments, Action<string> apply)
    {
        foreach (var button in segments.Children.OfType<RadioButton>())
        {
            button.Checked += (_, _) =>
            {
                if (!_loading && button.Tag is string value) apply(value);
            };
        }
    }

    /// <summary>현재 값의 선택지를 고른다. 설정 파일에만 있는 값이면 아무것도 고르지 않는다 (카드 설명에 값을 보여 준다).</summary>
    private static void Select(Panel segments, string current)
    {
        foreach (var button in segments.Children.OfType<RadioButton>())
            button.IsChecked = string.Equals(button.Tag as string, current, StringComparison.OrdinalIgnoreCase);
    }

    // ---------------- 모델·서버 상태·자동 실행 ----------------

    private void OnModelChanged(string model)
    {
        if (string.Equals(model, Settings.Server.Model, StringComparison.OrdinalIgnoreCase)) return;
        if (_controller.ModelLockReason() is not null)
        {
            RefreshValues(); // 원래 값으로 되돌리고 이유를 보여 준다
            return;
        }
        _controller.SwitchModel(model);
    }

    /// <summary>모델을 바꿀 수 있는지와 서버 상태(로딩 중 등)를 보여 준다. 서버 상태가 바뀔 때도 불린다.</summary>
    public void RefreshModelLock()
    {
        var reason = _controller.ModelLockReason();
        ModelSegments.IsEnabled = reason is null;
        ModelCard.Description = reason ?? Settings.Server.Model.ToLowerInvariant() switch
        {
            "2.0" => "정확합니다. GPU가 있으면 이쪽",
            "nano" => "가볍습니다. CPU에서도 빠릅니다",
            _ => $"설정 파일의 값을 씁니다: {Settings.Server.Model}",
        };

        var (state, text) = _controller.ServerSummary();
        ServerStatus.Text = text;
        ServerDot.SetResourceReference(Shape.FillProperty, state switch
        {
            ServerState.Ready => "SystemFillColorSuccessBrush",
            ServerState.Error => "SystemFillColorCriticalBrush",
            _ => "SystemFillColorCautionBrush",
        });
        if (state == ServerState.Error) ServerStatus.SetResourceReference(ForegroundProperty, "SystemFillColorCriticalBrush");
        else ServerStatus.ClearValue(ForegroundProperty);
        RefreshServerCard();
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
        HotkeyButton.Content = capturing ? "취소" : "바꾸기";
    }

    private void ToggleCapture()
    {
        if (_capturing)
        {
            CancelCapture();
            ShowHotkeyHint("취소했습니다.");
            return;
        }
        if (_hook is null)
        {
            ShowHotkeyHint("키보드 훅이 없어 단축키를 바꿀 수 없습니다 (로그 확인).", error: true);
            return;
        }
        _capturing = true;
        SetCapturingLook(true);
        ShowKeys([]);
        ShowHotkeyHint("보조키 두 개(Ctrl+Win 등)나 보조키+키 하나(Alt+Caps Lock 등)를 누르고 떼세요 · Esc 취소", transient: false);
        _captureTimeout.Start();
        _hook.BeginCapture(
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
        _hook?.CancelCapture();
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
        HotkeyHint.Text = text;
        if (error) HotkeyHint.SetResourceReference(ForegroundProperty, "SystemFillColorCriticalBrush");
        else HotkeyHint.ClearValue(ForegroundProperty); // 스타일의 테마 색으로
        _hintReset.Stop();
        if (transient && text != HoldTapHint) _hintReset.Start();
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
            var devices = DictationController.SafeListMicrophones();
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
            if (chosen.Id is not null && devices.All(d => d.Id != chosen.Id))
            {
                // 연결이 끊긴 장치는 그대로 선택해 두되 표시만 한다 (녹음은 기본 장치로)
                MicCombo.Items.Add(new ComboBoxItem
                {
                    Content = $"{chosen.Name ?? chosen.Id} (연결 안 됨 · 기본 마이크로 녹음)",
                    Tag = new AudioDevice(chosen.Id, chosen.Name ?? chosen.Id),
                });
            }
            SelectMicrophone();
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
            var id = Settings.Microphone.Id;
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
            MicHint.Text = message;
        });
        try
        {
            recorder.Start(Settings.Microphone);
        }
        catch (RecorderException ex)
        {
            recorder.Dispose();
            MicHint.Text = ex.Message;
            SetMicTestChecked(false);
            return;
        }
        _micTest = recorder;
        MicHint.Text = recorder.FellBackToDefault
            ? $"설정한 마이크가 없어 기본 마이크({recorder.DeviceName})로 테스트 중 · 30초 뒤 자동으로 꺼집니다"
            : $"{recorder.DeviceName}에 대고 말해 보세요 · 30초 뒤 자동으로 꺼집니다";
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
            MicHint.Text = "";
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
