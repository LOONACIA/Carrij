using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Voxt.Presentation;
using Voxt.Server;

namespace Voxt.UI;

/// <summary>
/// 설정 창. 바꾸는 즉시 적용·저장한다 (트레이 메뉴와 같은 <see cref="SettingsService"/>를 쓴다).
/// 맨 위에 단축키와 마이크, 그 아래 자주 바꾸는 설정, 숫자로 조정하는 값은 접힌 "세부 조정", 문제 해결·받은 모델·버전은 접힌 "고급" 안에 둔다.
/// 서버 연결(같은 네트워크의 원격 서버 찾기·페어링)은 SettingsWindow.Server.cs. 서버 폴더·장치·시간 제한은 settings.json에서만.
/// </summary>
internal partial class SettingsWindow : Window
{
    private readonly SettingsService _service;
    private readonly DictationService _controller;
    private readonly SettingsViewModel _viewModel;

    /// <summary>열 때 고르지 않은 상태면 "어디서 받아쓸까요?"를 띄울지 (화면 미리보기는 끈다: 대화 상자는 화면에 뜬다).</summary>
    public bool PromptOnOpen { get; init; } = true;

    private AppSettings Settings => _service.Current;

    public SettingsWindow(SettingsService service, DictationService controller, SettingsViewModel viewModel, BitmapSource? icon)
    {
        _service = service;
        _viewModel = viewModel;
        _controller = controller;
        InitializeComponent();
        if (icon is not null) Icon = icon;
        // 종이 색: Windows 앱 테마(밝게·어둡게)를 따르고, 바뀌면 다시 칠한다
        ApplyPaper(Paper.SystemIsDark());
        MinimizeButton.Click += (_, _) => SystemCommands.MinimizeWindow(this);
        CloseButton.Click += (_, _) => SystemCommands.CloseWindow(this);
        // 제목 표시줄을 직접 그리면 최대화했을 때 창이 화면 밖으로 테두리 두께만큼 넘친다: 그만큼 안으로
        StateChanged += (_, _) => Frame.Margin = WindowState == WindowState.Maximized ? new Thickness(8) : new Thickness(0);
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        // 처음 실행에 모델이 없으면 창이 그려진 뒤 "어디서 받아쓸까요?"를 띄운다
        ContentRendered += (_, _) =>
        {
            if (PromptOnOpen) Dispatcher.BeginInvoke(PromptServerChoice, System.Windows.Threading.DispatcherPriority.Background);
        };
        // 접힌 상태가 스크롤 없이 다 보이는 높이로 열되, 작은 화면에서는 화면 안에 들어오게
        Height = Math.Max(MinHeight, Math.Min(Height, SystemParameters.WorkArea.Height - 40));

        viewModel.Hotkey.PropertyChanged += OnHotkeyPropertyChanged;
        DrawHotkeyBorder();
        DrawHotkeyHint();

        // 받아쓰기
        viewModel.Transcription.PendingRemote = () => _wantRemote;
        viewModel.Transcription.ModelRefreshed += RefreshServerStatus;
        viewModel.Transcription.PropertyChanged += OnTranscriptionPropertyChanged;
        ModelSegments.MouseEnter += (_, _) => viewModel.Transcription.Refresh();

        // 마이크
        MicCombo.DropDownOpened += (_, _) => viewModel.Microphone.RefreshMicrophones();

        InitServerPicker();
        viewModel.InstalledModels.Deleted += OnModelDeleted;
        Maintenance.ExpandedChanged += expanded =>
        {
            if (expanded) viewModel.InstalledModels.RefreshCommand.Execute(null);
        };

        Activated += (_, _) =>
        {
            viewModel.Hotkey.OnWindowActivated();
            RefreshModelLock();
            viewModel.Behavior.RefreshAutostart();
        };
        Deactivated += (_, _) => viewModel.Hotkey.OnWindowDeactivated();
        viewModel.Microphone.PropertyChanged += OnMicrophonePropertyChanged;

        viewModel.Microphone.RefreshMicrophones();
        viewModel.Refresh();
        DataContext = viewModel;
    }

    // ---------------- 값 표시 ----------------

    /// <summary>원격 서버의 모델 이름: 아직 모르면 흐린 잉크로 (테마가 바뀌어도 따라가게 리소스로 칠한다).</summary>
    private void OnTranscriptionPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TranscriptionViewModel.RemoteText) or nameof(TranscriptionViewModel.RemoteTextFaint))
            ModelRemote.SetResourceReference(ForegroundProperty, _viewModel.Transcription.RemoteTextFaint ? "InkFaint" : "Ink");
    }

    private void OnModelDeleted() => _localModelKey = null; // 받을 크기가 바뀌었다

    private void OnHotkeyPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HotkeyViewModel.IsCapturing)) DrawHotkeyBorder();
        if (e.PropertyName == nameof(HotkeyViewModel.Hint)) DrawHotkeyHint();
    }

    private void DrawHotkeyBorder() => Hero.SetResourceReference(Border.BorderBrushProperty,
        _viewModel.Hotkey.IsCapturing ? "AccentFillColorDefaultBrush" : "CardStrokeColorDefaultBrush");

    private void DrawHotkeyHint() => DrawHint(HotkeyHint, _viewModel.Hotkey.Hint);

    private void OnMicrophonePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MicrophoneViewModel.Hint)) DrawHint(MicHint, _viewModel.Microphone.Hint);
    }

    private void DrawHint(TextBlock target, Hint hint) => SetHint(target, hint.Text, hint.Tone, hint.Announce);

    /// <summary>서버 상태가 바뀔 때 모델 카드와 서버 표시를 함께 갱신한다.</summary>
    public void RefreshModelLock() => _viewModel.Transcription.Refresh();

    private void RefreshServerStatus()
    {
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
    public void RefreshUpdate() => _viewModel.Update.Refresh();

    private Style Res(string key) => (Style)FindResource(key);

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

    // ---------------- 창 ----------------

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // 저장 버튼 없이 바로 적용되므로 Esc로 닫는다 (단축키 입력 중의 Esc는 키보드 훅이 가로챈다)
        if (!e.Handled && e.Key == Key.Escape && !_viewModel.Hotkey.IsCapturing)
        {
            e.Handled = true;
            if (!HandleServerEscape()) Close();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; // 정적 이벤트라 떼지 않으면 창이 남는다
        _viewModel.Transcription.ModelRefreshed -= RefreshServerStatus;
        _viewModel.Transcription.PropertyChanged -= OnTranscriptionPropertyChanged;
        _viewModel.InstalledModels.Deleted -= OnModelDeleted;
        _viewModel.Microphone.PropertyChanged -= OnMicrophonePropertyChanged;
        _viewModel.Hotkey.PropertyChanged -= OnHotkeyPropertyChanged;
        _viewModel.Dispose();
        StopServerPicker();
        _service.Flush();
        base.OnClosed(e);
    }
}
