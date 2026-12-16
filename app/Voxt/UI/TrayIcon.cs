using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Voxt.Audio;
using Forms = System.Windows.Forms;

namespace Voxt.UI;

internal enum TrayState { Idle, Recording, Working, Loading, Error }

internal sealed record HistoryItem(DateTime Time, string Text);

/// <summary>메뉴를 열 때의 설정 상태.</summary>
/// <param name="ModelLockReason">모델을 바꿀 수 없을 때 그 이유 (녹음·변환 중, 외부 서버).</param>
/// <param name="AutoLanguageLabel">"자동 감지" 항목 이름 (짧은 녹음 규칙 포함).</param>
internal sealed record TrayMenuState(
    string Model,
    string? ModelLockReason,
    string Language,
    string AutoLanguageLabel,
    string TranscriptMode,
    AutostartState Autostart,
    string? MicrophoneId,
    IReadOnlyList<AudioDevice> Microphones);

/// <summary>트레이 아이콘과 메뉴. 아이콘 색: 대기(회색) / 녹음(빨강) / 변환(주황) / 로딩(파랑) / 오류(진한 빨강 + 느낌표).</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon = new();
    private readonly Forms.ContextMenuStrip _menu = new();
    private readonly Forms.ToolStripMenuItem _statusItem = new() { Enabled = false };
    private readonly Forms.ToolStripMenuItem _historyItem = new("최근 기록 다시 복사");
    private readonly Forms.ToolStripMenuItem _retryItem = new("마지막 녹음 다시 받아쓰기");
    private readonly Forms.ToolStripMenuItem _modelItem = new("모델");
    private readonly Forms.ToolStripMenuItem _languageItem = new("언어");
    private readonly Forms.ToolStripMenuItem _modeItem = new("받아쓰기 방식");
    private readonly Forms.ToolStripMenuItem _micItem = new("마이크");
    private readonly Forms.ToolStripMenuItem _autostartItem = new("Windows 시작 시 자동 실행");
    private readonly Dictionary<TrayState, Icon> _icons = [];
    private readonly List<IntPtr> _iconHandles = [];

    public event Action<HistoryItem>? CopyHistoryRequested;
    public event Action? RetryLastRequested;
    public event Action? RestartServerRequested;
    public event Action? OpenSettingsRequested;
    public event Action? OpenLogsRequested;
    public event Action? ExitRequested;
    public event Action<string>? ModelSelected;
    public event Action<string>? LanguageSelected;
    public event Action<string>? TranscriptModeSelected;
    /// <summary>null이면 Windows 기본 장치.</summary>
    public event Action<AudioDevice?>? MicrophoneSelected;
    public event Action? SettingsRequested;
    /// <summary>true면 켜기, false면 끄기.</summary>
    public event Action<bool>? AutostartToggled;

    /// <summary>메뉴를 열 때 현재 설정을 가져온다.</summary>
    public Func<TrayMenuState>? MenuStateProvider { get; set; }

    /// <summary>메뉴를 열 때 최근 기록을 가져온다 (최신순).</summary>
    public Func<IReadOnlyList<HistoryItem>> HistoryProvider { get; set; } = () => [];

    /// <summary>메뉴를 열 때 "마지막 녹음 다시 변환"을 쓸 수 있는지.</summary>
    public Func<bool> CanRetry { get; set; } = () => false;

    public TrayIcon()
    {
        foreach (var state in Enum.GetValues<TrayState>()) _icons[state] = CreateIcon(state);

        _menu.Items.Add(_statusItem);
        _menu.Items.Add(new Forms.ToolStripSeparator());
        _menu.Items.Add(_historyItem);
        _retryItem.Click += (_, _) => RetryLastRequested?.Invoke();
        _menu.Items.Add(_retryItem);
        _menu.Items.Add(new Forms.ToolStripSeparator());
        _menu.Items.Add(_modelItem);
        _menu.Items.Add(_languageItem);
        _menu.Items.Add(_modeItem);
        _menu.Items.Add(_micItem);
        var settingsItem = new Forms.ToolStripMenuItem("설정...", null, (_, _) => SettingsRequested?.Invoke());
        settingsItem.Font = new Font(settingsItem.Font, System.Drawing.FontStyle.Bold); // 아이콘 더블클릭과 같은 동작
        _menu.Items.Add(settingsItem);
        _menu.Items.Add(new Forms.ToolStripSeparator());
        _autostartItem.Click += (_, _) => AutostartToggled?.Invoke(!_autostartItem.Checked);
        _menu.Items.Add(_autostartItem);
        _menu.Items.Add(new Forms.ToolStripMenuItem("서버 다시 시작", null, (_, _) => RestartServerRequested?.Invoke()));
        _menu.Items.Add(new Forms.ToolStripMenuItem("설정 파일 열기", null, (_, _) => OpenSettingsRequested?.Invoke()));
        _menu.Items.Add(new Forms.ToolStripMenuItem("로그 폴더 열기", null, (_, _) => OpenLogsRequested?.Invoke()));
        _menu.Items.Add(new Forms.ToolStripSeparator());
        _menu.Items.Add(new Forms.ToolStripMenuItem("종료", null, (_, _) => ExitRequested?.Invoke()));
        _menu.Opening += (_, _) => RebuildDynamicItems();

        _icon.ContextMenuStrip = _menu;
        _icon.DoubleClick += (_, _) => SettingsRequested?.Invoke();
        _icon.Icon = _icons[TrayState.Loading];
        _icon.Text = "voxt";
        _icon.Visible = true;
    }

    public void SetState(TrayState state, string status)
    {
        _icon.Icon = _icons[state];
        var text = $"voxt · {status}";
        _icon.Text = text.Length > 127 ? text[..127] : text;
        _statusItem.Text = text.Length > 80 ? text[..80] + "…" : text;
    }

    private static readonly (string Value, string Label)[] ModelChoices =
        [("2.0", "2.0 · 정확 (GPU 권장)"), ("nano", "nano · 가벼움 (CPU에서도 빠름)")];

    private static readonly (string Value, string Label)[] ModeChoices =
        [("clean", "정리 · 군더더기를 덜고 읽기 좋게"), ("verbatim", "그대로 · 말한 대로 모두")];

    private void RebuildDynamicItems()
    {
        _retryItem.Enabled = CanRetry();
        RebuildHistory();
        if (MenuStateProvider?.Invoke() is not { } state) return;

        _modelItem.Text = $"모델: {state.Model}";
        FillChoices(_modelItem, ModelChoices, state.Model, state.ModelLockReason, v => ModelSelected?.Invoke(v));

        (string Value, string Label)[] languages = [("auto", state.AutoLanguageLabel), ("ko", "한국어"), ("en", "English")];
        _languageItem.Text = $"언어: {LanguageName(state.Language)}";
        FillChoices(_languageItem, languages, state.Language, null, v => LanguageSelected?.Invoke(v));

        _modeItem.Text = $"받아쓰기 방식: {ModeName(state.TranscriptMode)}";
        FillChoices(_modeItem, ModeChoices, state.TranscriptMode, null, v => TranscriptModeSelected?.Invoke(v));

        RebuildMicrophones(state);

        _autostartItem.Checked = state.Autostart == AutostartState.On;
        _autostartItem.Text = state.Autostart switch
        {
            AutostartState.OtherPath => "Windows 시작 시 자동 실행 (다른 위치의 voxt가 등록됨)",
            AutostartState.DisabledInTaskManager => "Windows 시작 시 자동 실행 (작업 관리자에서 꺼짐)",
            _ => "Windows 시작 시 자동 실행",
        };
    }

    private void RebuildMicrophones(TrayMenuState state)
    {
        ClearDropDown(_micItem);
        var selected = state.Microphones.FirstOrDefault(d => d.Id == state.MicrophoneId);
        _micItem.Text = state.MicrophoneId is null ? "마이크: Windows 기본 마이크"
            : $"마이크: {Shorten(selected?.Name ?? "연결 안 됨 (기본 마이크 사용)", 40)}";
        var defaultItem = new Forms.ToolStripMenuItem("Windows 기본 마이크") { Checked = state.MicrophoneId is null };
        defaultItem.Click += (_, _) => MicrophoneSelected?.Invoke(null);
        _micItem.DropDownItems.Add(defaultItem);
        if (state.Microphones.Count > 0) _micItem.DropDownItems.Add(new Forms.ToolStripSeparator());
        foreach (var device in state.Microphones)
        {
            var item = new Forms.ToolStripMenuItem(device.Name.Replace("&", "&&")) { Checked = device.Id == state.MicrophoneId };
            item.Click += (_, _) => MicrophoneSelected?.Invoke(device);
            _micItem.DropDownItems.Add(item);
        }
    }

    private static string Shorten(string text, int max) => text.Length > max ? text[..max] + "…" : text;

    /// <summary>설정 창 아이콘 (대기 상태 아이콘).</summary>
    public BitmapSource CreateWindowIcon() =>
        Imaging.CreateBitmapSourceFromHIcon(_icons[TrayState.Idle].Handle, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());

    public static string LanguageName(string code) => code.ToLowerInvariant() switch
    {
        "auto" => "자동",
        "ko" => "한국어",
        "en" => "English",
        _ => code,
    };

    /// <summary>받아쓰기 방식(transcript_mode)의 화면 이름. 설정 창의 선택지와 같은 말.</summary>
    public static string ModeName(string mode) => mode.ToLowerInvariant() switch
    {
        "clean" => "정리",
        "verbatim" => "그대로",
        _ => mode,
    };

    /// <summary>하위 메뉴를 선택지로 채운다. 설정 파일에만 있는 값이면 맨 위에 표시한다.</summary>
    private static void FillChoices(Forms.ToolStripMenuItem parent, IEnumerable<(string Value, string Label)> choices,
        string current, string? lockReason, Action<string> onSelect)
    {
        ClearDropDown(parent);
        bool found = false;
        foreach (var (value, label) in choices)
        {
            bool isCurrent = string.Equals(value, current, StringComparison.OrdinalIgnoreCase);
            found |= isCurrent;
            var item = new Forms.ToolStripMenuItem(label) { Checked = isCurrent, Enabled = lockReason is null };
            if (!isCurrent) item.Click += (_, _) => onSelect(value);
            parent.DropDownItems.Add(item);
        }
        if (!found)
            parent.DropDownItems.Insert(0, new Forms.ToolStripMenuItem($"{current} (설정 파일)") { Checked = true, Enabled = false });
        if (lockReason is not null)
        {
            parent.DropDownItems.Insert(0, new Forms.ToolStripSeparator());
            parent.DropDownItems.Insert(0, new Forms.ToolStripMenuItem(lockReason) { Enabled = false });
        }
    }

    private static void ClearDropDown(Forms.ToolStripMenuItem parent)
    {
        var items = parent.DropDownItems.Cast<Forms.ToolStripItem>().ToList();
        parent.DropDownItems.Clear();
        foreach (var item in items) item.Dispose();
    }

    private void RebuildHistory()
    {
        ClearDropDown(_historyItem);
        var history = HistoryProvider();
        _historyItem.Enabled = history.Count > 0;
        foreach (var entry in history)
        {
            var oneLine = entry.Text.ReplaceLineEndings(" ");
            var label = oneLine.Length > 48 ? oneLine[..48] + "…" : oneLine;
            var item = new Forms.ToolStripMenuItem($"{entry.Time:HH:mm}  {label.Replace("&", "&&")}");
            item.Click += (_, _) => CopyHistoryRequested?.Invoke(entry);
            _historyItem.DropDownItems.Add(item);
        }
    }

    /// <summary>
    /// 타자기 키 모양: 아이보리 키 면에 잉크 테. 상태는 테 색과 가운데 표시로 구분한다.
    /// 대기: 잉크 테 + 세리프 "v" · 녹음: 빨간 테 + 빨간 점 · 변환: 황토 테 + 점 세 개 · 로딩: 연한 테 + 연한 "v" · 오류: 빨간 테 + "!"
    /// </summary>
    private Icon CreateIcon(TrayState state)
    {
        var ink = Color.FromArgb(0x2E, 0x29, 0x23);
        var red = Color.FromArgb(Paper.RibbonRed.R, Paper.RibbonRed.G, Paper.RibbonRed.B);
        var amber = Color.FromArgb(0xB0, 0x74, 0x1C);
        var faint = Color.FromArgb(0x9C, 0x91, 0x80);
        var ring = state switch
        {
            TrayState.Recording or TrayState.Error => red,
            TrayState.Working => amber,
            TrayState.Loading => faint,
            _ => ink,
        };
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            g.Clear(Color.Transparent);
            using (var ringBrush = new SolidBrush(ring)) g.FillEllipse(ringBrush, 0.5f, 0.5f, 31, 31);
            using (var face = new SolidBrush(Color.FromArgb(0xFB, 0xF8, 0xF1))) g.FillEllipse(face, 4.5f, 4.5f, 23, 23);

            switch (state)
            {
                case TrayState.Recording:
                    using (var dot = new SolidBrush(red)) g.FillEllipse(dot, 10, 10, 12, 12);
                    break;
                case TrayState.Working:
                    using (var dots = new SolidBrush(amber))
                    {
                        for (int i = 0; i < 3; i++) g.FillEllipse(dots, 8.5f + i * 5.5f, 14, 4, 4);
                    }
                    break;
                case TrayState.Error:
                    using (var mark = new SolidBrush(red))
                    {
                        g.FillRectangle(mark, 14.5f, 8, 3, 10);
                        g.FillEllipse(mark, 14, 20, 4, 4);
                    }
                    break;
                default:
                    DrawLetter(g, "v", state == TrayState.Loading ? faint : ink);
                    break;
            }
        }
        IntPtr handle = bmp.GetHicon();
        _iconHandles.Add(handle);
        return Icon.FromHandle(handle);
    }

    private static void DrawLetter(Graphics g, string letter, Color color)
    {
        using var font = new Font("Georgia", 17f, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color);
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(letter, font, brush, new RectangleF(0, -2, 32, 32), format);
    }

    private static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
        foreach (var icon in _icons.Values) icon.Dispose();
        foreach (var handle in _iconHandles) DestroyIcon(handle);
    }
}
