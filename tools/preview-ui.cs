#!/usr/bin/env dotnet
// Avalonia 공용 화면 미리보기. Headless + Skia로 그려 사용자 화면과 포커스를 건드리지 않는다.
//   dotnet run tools/preview-ui.cs -- <출력 폴더> [--os mac|windows] [장면...]
// --os 생략 시 현재 운영체제. 장면을 생략하면 전부 그린다.
// controls 공용 컨트롤, local 이 PC, remote 원격, pending 연결 전, status 서버 상태,
// choose 첫 실행, update 업데이트, server-update 원격 서버 업데이트, share 이 PC의 서버 공유(Windows), combo 서버 목록, caption 제목 단추(Windows만), a11y 자동화 트리,
// permission 단축키 권한 없음(macOS 27.3 안내). permission-override: 오버라이드만 남음(다시 여는 안내 없음).
// overlay 오버레이는 테마 구분 없이 overlay-<상태>.png
// <장면>[-<단계>]-<Light|Dark>.png 및 a11y[-controls|-models|-servers|-pair].txt
#:project ../app/Voxt.Ui/Voxt.Ui.csproj
#:package Avalonia.Headless@12.2.2
#:package Avalonia.Skia@12.2.2
#:property AssemblyName=voxt-preview
#:property PublishAot=false
#:property NuGetAudit=false

using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Voxt.Presentation;
using Voxt.Ui;
using Voxt.Ui.Controls;

using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Voxt;
using Voxt.Audio;
using Voxt.Input;
using Voxt.Output;
using Voxt.Client;

string[] all = ["controls", "local", "remote", "pending", "status", "choose", "update", "server-update", "share", "combo", "caption", "a11y", "overlay", "permission", "permission-override"];
var options = args.ToList();
int index = options.IndexOf("--os");
if (index >= 0)
{
    UiPlatform.IsMac = options.ElementAtOrDefault(index + 1) switch
    {
        "mac" => true, "windows" => false, _ => throw new ArgumentException("--os mac|windows")
    };
    options.RemoveRange(index, 2);
}
if (options.Count == 0 || options.Skip(1).Except(all).Any())
    throw new ArgumentException("dotnet run tools/preview-ui.cs -- <출력 폴더> [--os mac|windows] [장면...]");
var output = Directory.CreateDirectory(options[0]).FullName;
var conventions = UiPlatform.IsMac ? PlatformConventions.MacOS : PlatformConventions.Windows;
AppBuilder.Configure<Application>().UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();
var app = Application.Current!;
UiTheme.Apply(app);

foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
foreach (var name in options.Count == 1 ? all : options.Skip(1))
{
    if (name == "caption" && UiPlatform.IsMac || name == "a11y" && theme == ThemeVariant.Dark) continue;
    if (name == "overlay")
    {
        if (theme == ThemeVariant.Light) Overlay();
        continue;
    }
    if (name != "controls")
    {
        RunScene(name, theme);
        continue;
    }
    var scene = new ControlsScene();
    var window = new Window
    {
        RequestedThemeVariant = theme, Width = 640, SizeToContent = SizeToContent.Height,
        Content = scene.Create(), Title = "voxt 설정"
    };
    window.Show();
    Dispatcher.UIThread.RunJobs();
    scene.Edit.Focus(NavigationMethod.Tab);
    Dispatcher.UIThread.RunJobs();
    using var bitmap = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("그릴 수 없습니다.");
    bitmap.Save(Path.Combine(output, $"controls-{theme.Key}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    if (theme == ThemeVariant.Light)
    {
        using var writer = File.CreateText(Path.Combine(output, "a11y-controls.txt"));
        Dump(ControlAutomationPeer.CreatePeerForElement(window)!, writer, 0);
    }
    window.Close();
}

void Overlay()
{
    var window = new OverlayWindow { Background = Brush.Parse("#D8D8D8") };
    using var overlay = new OverlayPresenter(window, new PreviewPorts(output));
    (string Name, Action Show)[] states =
    [
        ("recording", () => { overlay.ShowStatus(OverlayKind.Recording, ""); overlay.SetLevel(0.6f); }),
        ("working", () => overlay.ShowStatus(OverlayKind.Working, "")),
        ("pasted", () => overlay.ShowStatus(OverlayKind.Success, "")),
        ("copied", () => overlay.ShowStatus(OverlayKind.Info, "관리자 권한 창이라 클립보드에 복사함 (Ctrl+V로 붙여넣기)")),
        ("warning", () => overlay.ShowStatus(OverlayKind.Warning, "기본 마이크로 녹음", "고른 마이크가 연결돼 있지 않음")),
        ("error", () => overlay.ShowStatus(OverlayKind.Error, "받아쓰기 실패", "서버에 연결할 수 없음 · 다시 말해 주세요")),
    ];
    try
    {
        foreach (var (name, show) in states)
        {
            show();
            Settle();
            Thread.Sleep(900);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Settle();
            using var image = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("그릴 수 없습니다.");
            image.Save(Path.Combine(output, $"overlay-{name}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
    }
    finally
    {
        window.Close();
    }
}

void RunScene(string scene, ThemeVariant theme)
{
    var dir = Directory.CreateTempSubdirectory("voxt-preview-");
    try
    {
        OpenSettings(scene, theme, dir.FullName);
    }
    finally
    {
        dir.Delete(recursive: true);
    }
}

void OpenSettings(string scene, ThemeVariant theme, string directory)
{
    var ports = new PreviewPorts(directory);
    var settings = SettingsStore.Load(ports.SettingsFile, out _);
    if (scene == "choose") settings.Server.RunLocal = false;
    if (scene == "share") settings.Server.Share = true;
    if (scene is "remote" or "server-update")
    {
        settings.Server.Url = "http://192.168.0.10:8765";
        settings.Server.Name = "Mac";
    }
    // model-status는 실행기를 거치지 않는다. 번들 서버가 있는 경로에서는 실행하지 않는다.
    if (ServerHost.FindServerExecutable(settings.Server.Directory) != null)
        throw new InvalidOperationException("서버 실행 파일이 없는 폴더에서 미리보기를 실행하세요.");
    using var service = new SettingsService(settings, ports.SettingsFile, TimeSpan.Zero);
    var client = new TranscriptionClient();
    client.Dispose(); // 실수로 HTTP 메서드를 불러도 소켓을 열 수 없게 한다.
    var discovery = new ServerDiscovery(ports);
    using var server = new ServerHost(settings.Server, client, ports, discovery, conventions);
    var hotkey = Hotkey.Parse(settings.Hotkey, conventions);
    var machine = new HotkeyStateMachine(hotkey, settings.HoldThresholdMs);
    var version = typeof(SettingsWindow).Assembly.GetName().Version;
    var updater = new Updater(ports, version);
    using var controller = new DictationService(service, machine, hotkey, server, discovery, client,
        ports.Create(true), ports, ports, ports, ports, ports, conventions: conventions,
        firewall: UiPlatform.IsMac ? null : new PreviewFirewall());
    var vm = new SettingsViewModel(service, controller, updater, ports, ports, ports, ports, ports,
        () => null, () => "미리보기에서는 단축키를 등록하지 않습니다",
        ports, ports, () => { }, () => { }, version?.ToString(3) ?? "?", ports, conventions: conventions,
        missingPermissions: scene switch
        {
            "permission" => () => [new("입력 모니터링", "단축키를 누른 것을 알아챕니다. 켜면 macOS가 voxt를 다시 엽니다", "x-apple.systempreferences:", QuitsApp: true),
                                   new("시스템 및 앱 보호 기능 오버라이드", "받아쓴 글을 붙여 넣습니다. ‘모든 앱’으로 허용하세요", "x-apple.systempreferences:")],
            "permission-override" => () => [new("시스템 및 앱 보호 기능 오버라이드", "받아쓴 글을 붙여 넣습니다. ‘모든 앱’으로 허용하세요", "x-apple.systempreferences:")],
            _ => null,
        });
    var w = new SettingsWindow(service, vm)
    {
        PromptOnOpen = false, Height = 2400, RequestedThemeVariant = theme
    };
    void SetServerStatus(ServerStatus status)
    {
        server.SetStatus(default, status);
        vm.RefreshModelLock();
    }
    void Snap(string step = "", Window? window = null, Control? part = null)
    {
        Settle();
        string file = Path.Combine(output, $"{scene}{(step == "" ? "" : "-" + step)}-{theme.Key}.png");
        if (part != null)
        {
            using var image = new Avalonia.Media.Imaging.RenderTargetBitmap(PixelSize.FromSize(part.Bounds.Size, 1));
            image.Render(part);
            image.Save(file, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            return;
        }
        using var frame = (window ?? w).CaptureRenderedFrame() ?? throw new InvalidOperationException(scene);
        frame.Save(file, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }
    void Write(string name)
    {
        Settle();
        using var writer = File.CreateText(Path.Combine(output, name));
        Dump(ControlAutomationPeer.CreatePeerForElement(w)!, writer, 0);
    }
    w.Show();
    try
    {
        Settle();
        switch (scene)
        {
            case "permission":
            case "permission-override":
                Snap();
                break;
            case "local":
            {
                Snap();
                w.Advanced.IsExpanded = true;
                w.Maintenance.IsExpanded = true;
                var installed = vm.InstalledModels;
                var models = new InstalledModels("2.0", [new("2.0", 2_290_000_000), new("nano", 610_000_000)]);
                installed.Show(models, null);
                Snap("advanced");
                // "지우기"를 한 번 누른 뒤: 한 번 더 눌러 확인
                installed.Items.Single(item => item.Name == "nano").DeleteCommand.Execute(null);
                Snap("delete");
                break;
            }
            case "remote":
                // 원격 서버가 준비됨: 모델 칸에서 서버의 모델을 고른다
                SetServerStatus(new ServerStatus(ServerState.Ready, "준비됨", "CohereLabs/cohere-transcribe-2.0", "webgpu"));
                Snap();
                vm.Server.IsExpanded = true;
                Snap("expanded");
                // 유형 칸에서 "이 PC"를 고름 → 받기 확인 (서버 목록 대신). Esc로 원격 그대로
                vm.Server.ServerKindIndex = 0;
                Snap("local");
                // 이 컴퓨터에서 voxt 서버가 이미 돌고 있음을 찾은 뒤: 원격으로 연결하라는 안내 (가짜 찾기 결과)
                vm.Server.LocalServerHint = vm.Server.Search.LocalServerHint(new DiscoveredServer("맥미니._voxt._tcp.local", "맥미니", null, System.Net.IPAddress.Parse("192.168.0.10"), 8765, "2.0", null) { IsLocal = true });
                Snap("local-server");
                vm.Server.HandleEscape();
                Settle();
                // "연결 끊기"를 한 번 누른 뒤: 한 번 더 눌러 확인
                vm.Server.Search.Items.Single().ConnectCommand.Execute(null);
                Snap("disconnect");
                break;
            case "pending":
            {
                vm.Server.ServerKindIndex = 1; // 원격 서버
                Snap();
                // "명령 복사"를 누른 뒤: 기다리기는 돌리지 않고(실제 서버에 보내지 않게) 명령과 남은 시간만 보인다
                var invite = new ServerInvite((_, _, _) => throw new InvalidOperationException(),
                    _ => Task.FromResult<IReadOnlyList<DiscoveredServer>>([]));
                vm.Server.Invite.Show(invite, open: true);
                Snap("invite");
                // 찾은 서버에서 "연결"을 누른 뒤: 짧은 명령과 코드 칸 (위의 비밀값을 쓰므로 실제 서버에 보내지 않는다)
                vm.Server.Invite.Show(invite, open: false);
                vm.Server.Pairing.BeginPairing(new Uri("http://192.168.0.10:8765/"), "Mac", invite);
                Snap("pair");
                break;
            }
            case "status":
                // 서버를 띄우지 않고 ServerHost가 알리는 상태를 그대로 흉내 낸다 (앱의 StatusChanged 처리와 같은 순서)
                (string Step, ServerStatus Status)[] steps =
                [
                    ("download", new(ServerState.Loading, "모델 받는 중 (1.2/2.3GB, 52%)")),
                    ("ready", new(ServerState.Ready, "준비됨", "CohereLabs/cohere-transcribe-2.0", "cpu")),
                    ("error", new(ServerState.Error, "서버가 종료됐습니다 (코드 1). 모델 파일을 받지 못했습니다: 네트워크에 연결할 수 없음")),
                ];
                foreach (var (step, status) in steps)
                {
                    SetServerStatus(status);
                    Snap(step);
                }
                break;
            case "choose":
            {
                // 미리보기 폴더에는 서버 실행 파일이 없어 model-status 대신 답을 넣는다 (받다 만 1.2GB가 남은 2.0)
                vm.Server.LocalModel = new LocalModelStatus("2.0", false, 1_200_000_000, []);
                vm.Server.LocalModelKey = "2.0|auto";
                SetServerStatus(new ServerStatus(ServerState.Off, "받아쓸 곳을 고르지 않음"));
                Snap("first");

                var choice = new ServerChoiceViewModel("2.0", conventions)
                {
                    Model20Text = "정확합니다. CPU가 넉넉한 데스크톱에 · 2.3GB 받기",
                    ModelNanoText = "가볍고 빠릅니다. 노트북에 · 이미 받아 둠, 바로 시작",
                };
                var dialog = new ServerChoiceDialog(choice) { RequestedThemeVariant = theme, Background = w.Background };
                dialog.Show();
                Snap("dialog", dialog);
                // 이 컴퓨터에서 voxt 서버가 이미 돌고 있음을 찾은 뒤 (가짜 찾기 결과)
                choice.LocalServerHint = vm.Server.Search.LocalServerHint(new DiscoveredServer("맥미니._voxt._tcp.local", "맥미니", null, System.Net.IPAddress.Parse("192.168.0.10"), 8765, "2.0", null) { IsLocal = true });
                Snap("dialog-local-server", dialog);
                choice.LocalServerHint = Hint.Empty;
                choice.ChooseLocalCommand.Execute(null);
                Snap("dialog-model", dialog);
                dialog.Close();
                w.Dim.IsVisible = true;
                Snap("dim");
                w.Dim.IsVisible = false;
                // 유형 칸에서 "이 PC"를 고름 → 받기 확인
                vm.Server.ServerKindIndex = 0;
                Snap("confirm");
                vm.Server.WantLocal = false;
                // 받기 → 받는 중
                settings.Server.RunLocal = true;
                SetServerStatus(new ServerStatus(ServerState.Loading, "모델 받는 중 (1.4/2.3GB, 61%)", Downloading: true));
                Snap("downloading");
                SetServerStatus(new ServerStatus(ServerState.Error, "모델 로딩 실패: 디스크 공간이 부족합니다"));
                Snap("error");
                break;
            }
            case "update":
                SetUpdate(vm, updater, UpdatePhase.Available, "0.2.0", 0);
                Snap("available");
                SetUpdate(vm, updater, UpdatePhase.Downloading, "0.2.0", 42);
                w.Maintenance.IsExpanded = true;
                Snap("downloading");
                break;
            case "server-update":
            {
                // 원격 서버가 이 앱보다 예전 버전: 맨 위에 알림 → 업데이트하는 중 → 앱에서 할 수 없는 서버(명령 복사)
                SetServerStatus(new ServerStatus(ServerState.Ready, "준비됨", "CohereLabs/cohere-transcribe-2.0", "webgpu", Version: "0.0.1+abc1234"));
                Snap("available");
                var phase = typeof(ServerUpdateViewModel).GetField("_phase", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
                foreach (var step in new[] { "Updating", "NeedsCommand" })
                {
                    phase.SetValue(vm.ServerUpdate, Enum.Parse(phase.FieldType, step));
                    vm.ServerUpdate.Refresh();
                    Snap(step.ToLowerInvariant());
                }
                break;
            }
            case "share":
            {
                // 이 PC의 서버를 공유: 연결 코드를 보이는 중, 연결한 PC 두 대 (서버 실행 파일 없이 값을 채운다)
                SetServerStatus(new ServerStatus(ServerState.Ready, "준비됨", "CohereLabs/cohere-transcribe-2.0", "cpu"));
                var share = vm.Share;
                share.IsExpanded = true;
                Settle();
                share.Devices.Clear();
                share.Devices.Add(new SharedDeviceItem("노트북", "마지막 사용 2026-12-17 21:40", false, new CommunityToolkit.Mvvm.Input.RelayCommand(() => { })));
                share.Devices.Add(new SharedDeviceItem("거실 PC", "아직 쓰지 않음", true, new CommunityToolkit.Mvvm.Input.RelayCommand(() => { })));
                share.DevicesDescription = "연결한 PC 2대";
                share.CodeText = "482 917";
                share.CodeName = "연결 코드 4 8 2 9 1 7";
                share.CodeDescription = "다른 PC에서 '원격 서버 → 찾기 → DESKTOP → 연결'을 누르고 이 숫자를 입력하세요 · 5분 남음";
                share.CodeVisible = true;
                Snap("code");
                // 상대 PC: 앱이 공유하는 서버에 연결할 때는 명령 대신 코드만
                settings.Server.Share = false;
                vm.Server.ServerKindIndex = 1;
                vm.Server.Pairing.BeginPairing(new Uri("http://192.168.0.20:8765/"), "DESKTOP", hostedByApp: true);
                Snap("pair");
                // 주소를 직접 적어 어떤 서버인지 모를 때: Windows PC와 Mac을 함께 안내
                vm.Server.Pairing.BeginPairing(new Uri("http://192.168.0.20:8765/"), "192.168.0.20", hostedByApp: null);
                Snap("pair-manual");
                // 공용 네트워크에서 공유를 켜 둔 이 PC: 다른 PC가 닿지 못한다고 알린다
                vm.Server.Pairing.ClosePairing();
                vm.Server.ServerKindIndex = 0;
                settings.Server.Share = true;
                PreviewFirewall.Public = ["카페 Wi-Fi"];
                vm.Share.ForgetNetworks();
                vm.Share.Refresh();
                Settle();
                Snap("public");
                break;
            }
            case "caption":
            {
                // 두 단추를 동시에 가리킨 모습. 닫기는 실제 포인터 입력으로 누른다.
                var min = w.MinimizeButton;
                min.GetVisualDescendants().OfType<Border>().Single(x => x.Name == "Wash").Opacity = 0.08;
                min.Foreground = w.Foreground;
                var point = w.CloseButton.TranslatePoint(new Point(23, 23), w)!.Value;
                w.MouseMove(point);
                Snap("hover", part: w.TitleBar);
                w.MouseDown(point, MouseButton.Left);
                Snap("pressed", part: w.TitleBar);
                break;
            }
            case "combo":
            {
                w.ServerKindCombo.IsDropDownOpen = true;
                Settle();
                var item = (ComboBoxItem)w.ServerKindCombo.Items[1]!;
                item.Focus();
                Snap("open", part: w.ServerKindCombo.GetVisualDescendants().OfType<Popup>().Single().Child!);
                w.ServerKindCombo.IsDropDownOpen = false;
                break;
            }
            case "a11y":
            {
                Write("a11y.txt"); // 접힌 설정 창 (키캡, 음량 눈금)
                // 받은 모델 목록 (local 장면과 같은 값)
                w.Advanced.IsExpanded = true;
                w.Maintenance.IsExpanded = true;
                vm.InstalledModels.Show(new InstalledModels("2.0", [new("2.0", 2_290_000_000), new("nano", 610_000_000)]), null);
                Write("a11y-models.txt");
                // 원격 서버를 골라 펼친 카드: 같은 네트워크의 서버 목록, 그리고 "연결"을 누른 뒤의 코드 칸
                vm.Server.ServerKindIndex = 1;
                vm.Server.IsExpanded = true;
                Write("a11y-servers.txt");
                var invite = new ServerInvite((_, _, _) => throw new InvalidOperationException(),
                    _ => Task.FromResult<IReadOnlyList<DiscoveredServer>>([]));
                vm.Server.Pairing.BeginPairing(new Uri("http://192.168.0.10:8765/"), "Mac", invite);
                Write("a11y-pair.txt");
                break;
            }
        }
    }
    finally
    {
        w.Close();
        Settle();
    }
}

static void Settle() => Dispatcher.UIThread.RunJobs();

static void SetUpdate(SettingsViewModel vm, Updater u, UpdatePhase phase, string version, int percent)
{
    typeof(Updater).GetProperty(nameof(Updater.Phase))!.SetValue(u, phase);
    typeof(Updater).GetProperty(nameof(Updater.NewVersion))!.SetValue(u, version);
    typeof(Updater).GetProperty(nameof(Updater.Percent))!.SetValue(u, percent);
    vm.Update.Refresh();
}

static void Dump(AutomationPeer peer, TextWriter writer, int level)
{
    if (peer is ControlAutomationPeer { Owner.IsEffectivelyVisible: false }) return;
    if (peer.IsControlElement() || peer.IsContentElement())
    {
        writer.Write($"{new string(' ', level * 2)}{peer.GetAutomationControlType()} {peer.GetName()}");
        if (!string.IsNullOrEmpty(peer.GetHelpText())) writer.Write($"  도움말={peer.GetHelpText()}");
        if (peer.GetProvider<IExpandCollapseProvider>() is { } expand) writer.Write($"  {expand.ExpandCollapseState}");
        if (peer.GetProvider<IToggleProvider>() is { } toggle) writer.Write($"  {toggle.ToggleState}");
        if (peer.GetProvider<IValueProvider>() is { } value) writer.Write($"  값={value.Value}");
        if (peer.GetLiveSetting() != AutomationLiveSetting.Off) writer.Write($"  {peer.GetLiveSetting()}");
        if (peer.HasKeyboardFocus()) writer.Write("  포커스");
        writer.WriteLine();
        level++;
    }
    foreach (var child in peer.GetChildren() ?? []) Dump(child, writer, level);
}

sealed class ControlsScene
{
    public Button Edit { get; } = new() { Content = "바꾸기", Classes = { "ActionButton" } };

    private static Geometry Icon(string name) =>
        (Geometry)Application.Current!.FindResource("Icon" + name)!;

    private static CheckBox Switch(bool on) => new() { Classes = { "Switch" }, IsChecked = on };

    private static SettingCard Card(string icon, string title, string description, Control content) =>
        new() { Icon = Icon(icon), Header = title, Description = description, Content = content };

    public Control Create()
    {
        var choices = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var language in new[] { "자동", "한국어", "영어" })
            choices.Children.Add(new RadioButton { Classes = { "Segment" }, Content = language, Tag = language });
        Segments.SetValue(choices, "한국어");
        var segmentBox = new Border { Classes = { "SegmentGroup" }, Child = choices };

        var dim = Card("History", "클립보드 복원", "자동 붙여넣기를 켜면 쓸 수 있습니다.", Switch(true));
        dim.IsEnabled = false;
        dim.Opacity = (double)new RowOpacityConverter().Convert(false, typeof(double), null, System.Globalization.CultureInfo.InvariantCulture);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                Edit,
                new Button { Content = "적용", Classes = { "PrimaryButton" } },
                new Button { Content = "정말 지우기", Classes = { "ActionButton", "Confirming" } }
            }
        };

        var keys = new PlainItems
        {
            ItemsPanel = new Avalonia.Controls.Templates.FuncTemplate<Panel?>(() =>
                new StackPanel { Orientation = Orientation.Horizontal }),
            ItemsSource = new Control[] { Keycap("Ctrl"), new TextBlock { Classes = { "KeyPlus" }, Text = "+" }, Keycap("Win") }
        };
        var rows = new StackPanel
        {
            Margin = new Thickness(0, 0, 0, -1),
            Children =
            {
                Card("Power", "자동 실행", "로그인할 때 voxt를 시작합니다.", Switch(true)),
                Card("Paste", "자동 붙여넣기", "", Switch(false)),
                dim,
                Card("Language", "받아쓰기 언어", "말할 언어를 고릅니다.", segmentBox),
                Card("Tune", "누르고 있는 시간", "", new Stepper { Maximum = 1000, SmallChange = 50, Value = 300, Text = "300ms" }),
                Card("Settings", "단축키", "받아쓰기를 시작할 키입니다.", buttons),
                Card("Desktop", "마이크", "", new ComboBox { ItemsSource = new[] { "기본 마이크", "외장 마이크" }, SelectedIndex = 0 }),
                Card("Chat", "현재 단축키", "", keys),
                new SettingExpander { Header = "음성 인식 서버", Icon = Icon("Server"), Description = "받아쓸 곳을 고릅니다.",
                    Content = new Button { Content = "연결", Classes = { "ActionButton" } } },
                new SettingExpander { Header = "세부 조정", Icon = Icon("Wrench"), IsExpanded = true,
                    Rows = new StackPanel { Children =
                    {
                        new SettingCard { Classes = { "InnerRow" }, Header = "문장 부호", Content = Switch(true) },
                        new SettingCard { Classes = { "InnerRow" }, Header = "자동 줄바꿈", Content = Switch(false) }
                    } } },
                new StackPanel { Margin = new Thickness(18, 14), Spacing = 8, Children =
                {
                    new HintLine { Hint = new Hint("서버에 연결했습니다.") },
                    new HintLine { Hint = new Hint("마이크 입력이 작습니다.", HintTone.Warning) },
                    new HintLine { Hint = new Hint("서버에 연결할 수 없습니다.", HintTone.Error) }
                } },
                Icons()
            }
        };
        return new StackPanel { Margin = new Thickness(22, 0, 22, 24), Children =
        {
            new ContentControl { Classes = { "SectionHeader" }, Content = "받아쓰기" },
            new ContentControl { Classes = { "GroupCard" }, Content = rows }
        } };
    }

    private static Border Keycap(string key) => new()
    {
        Classes = { "Keycap" }, Child = new TextBlock { Classes = { "KeycapText" }, Text = key }
    };

    private static StackPanel Icons()
    {
        var icons = new StackPanel { Margin = new Thickness(18, 0, 18, 16), Spacing = 8, Orientation = Orientation.Horizontal };
        foreach (var name in "ChevronDown ChevronUp ChevronRight Settings Paste Power Desktop History Open Close Chat Language Wrench Minimize Model Server Tune Error Warning Check Mic Keyboard Download".Split(' '))
            icons.Children.Add(new PathIcon { Classes = { "Glyph" }, Data = Icon(name) });
        return icons;
    }
}

sealed class PreviewPorts(string directory) : IAppPaths, IUiDispatcher, IAutostart, IShell, IClipboard,
    ITrayStatus, IOverlay, IMicrophones, IAudioRecorderFactory, ITextOutput, IServerBrowser, IServerProcessLauncher
{
    public string DataDirectory => directory;
    public string LogDirectory => directory;
    public string SettingsFile => Path.Combine(directory, "settings.json");
    public bool CheckAccess() => Dispatcher.UIThread.CheckAccess();
    public void Post(Action action) => Dispatcher.UIThread.Post(action);
    private AutostartState _state;
    public AutostartState GetState() => _state;
    public void Enable() => _state = AutostartState.On;
    public void Disable() => _state = AutostartState.Off;
    public string Command => "voxt";
    public string? Opened { get; private set; }
    public void Open(string path) => Opened = path;
    public string? Clipboard { get; private set; }
    public bool TrySetText(string text) { Clipboard = text; return true; }
    public Task<PasteResult> PasteAsync(string text, PasteSettings settings)
    {
        TrySetText(text);
        return Task.FromResult(new PasteResult(PasteOutcome.CopiedOnly, ""));
    }
    public void SetStatus(string status) { }
    public void ShowNotice(string title, string text) { }
    public void ShowStatus(OverlayKind kind, string message, string? detail = null, TimeSpan? autoHide = null) { }
    public void SetDetail(string detail) { }
    public void SetLevel(float level) { }
    public void HideNow() { }
    public IReadOnlyList<AudioDevice> ListCapture() => [new("internal", "내장 마이크"), new("usb", "USB 마이크")];
    public AudioDevice GetDefaultCapture() => ListCapture()[0];
    public IAudioRecorder Create(bool keepSamples) => new Recorder();
    private sealed class Recorder : IAudioRecorder
    {
        public event Action<float>? Level { add { } remove { } }
        public event Action<string>? Failed { add { } remove { } }
        public bool IsRecording => false;
        public string? DeviceName => null;
        public bool FellBackToDefault => false;
        public void Start(MicrophoneSettings? microphone = null) { }
        public Task<RecordedAudio> StopAsync() => throw new NotSupportedException();
        public void Cancel() { }
        public void Dispose() { }
    }

    private static readonly ServiceInstance Mac = new("mac.local", [System.Net.IPAddress.Parse("192.168.0.10")],
        8765, new() { ["model"] = "2.0", ["id"] = "preview" });
    public IDisposable Browse(string serviceType, Action<string, ServiceInstance?> onInstance)
    {
        onInstance("Mac." + serviceType, Mac);
        return new CancellationTokenSource();
    }
    public Task<ServiceInstance?> ResolveAsync(string instance, TimeSpan timeout, CancellationToken ct) =>
        Task.FromResult<ServiceInstance?>(Mac);
    public IServerProcess Start(string exe, IReadOnlyList<string> args, string workingDirectory,
        IReadOnlyDictionary<string, string> extraEnvironment, Action<string> onStdout, Action<string> onStderr) =>
        throw new NotSupportedException();
}

sealed class PreviewFirewall : IFirewall
{
    public static IReadOnlyList<string> Public = [];
    public IReadOnlyList<string> PublicNetworks() => Public;
    public Task<bool> AllowAsync(int port) => Task.FromResult(true);
    public Task<bool> RemoveAsync(int port) => Task.FromResult(true);
}
