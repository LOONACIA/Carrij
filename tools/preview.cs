#!/usr/bin/env dotnet
// voxt 화면 미리보기 (AGENTS.md "검증"): 앱 창을 사용자 화면에 보이지 않게(화면 밖, 활성화 없이) 띄우고
// 밝은·어두운 테마로 그려 PNG로 저장한다. 실제 앱·서버·트레이 아이콘은 띄우지 않는다.
// .NET file-based app: 앱 프로젝트를 참조해 앱의 코드·화면·글꼴을 그대로 쓴다 (앱의 InternalsVisibleTo에 voxt-preview).
//
//   dotnet run tools/preview.cs -- <출력 폴더> [장면...]
//
// 장면 (생략하면 전부):
//   local    설정 창, 이 PC 서버. 세부 조정과 고급을 펼쳐 맨 아래까지 (받은 모델 목록, 지우기 확인)
//   remote   설정 창, 원격 서버에 연결해 둔 상태(모델 칸에서 서버의 모델을 고름). 서버 카드를 펼친 모습, 유형 칸에서 "이 PC"를 고른 받기 확인,
//            이 컴퓨터에서 voxt 서버가 이미 돌고 있을 때의 안내(local-server), "연결 끊기" 확인
//   pending  "원격 서버"를 골랐지만 아직 페어링하지 않은 상태, "명령 복사"를 누른 뒤(명령 두 줄과 남은 시간),
//            찾은 서버에서 "연결"을 누른 뒤(짧은 명령과 코드 칸)
//   status   설정 창 맨 위 카드의 서버 상태: 이 PC 서버가 모델을 받는 중, 준비됨, 오류
//   choose   처음 실행에 이 PC에 모델이 없을 때: "어디서 받아쓸까요?" 대화 상자(이 컴퓨터가 이미 서버일 때의 안내, 이 PC를 고른 뒤 모델 고르기)와 어둡게 덮인 설정 창, 고르지 않은 설정 창, 서버 카드의 받기 확인,
//            받는 중의 "그만 받기", 받다가 오류면 "다시 시도"
//   update   새 버전: 맨 위 카드의 알림 줄(나옴·받는 중)과 고급의 "버전" 줄
//   icon     exe·설치 파일 아이콘 voxt.ico(16~256px, 트레이 아이콘과 같은 그림)와 확인용 PNG.
//            저장소의 app/Voxt/voxt.ico를 바꾸려면 만든 파일을 그 자리에 복사한다
//   caption  제목 표시줄 단추의 올림·누름 (닫기 포함)
//   combo    고르기 목록(ComboBox)을 펼친 모습 (팝업을 열지 않고 화면 밖 창에 옮겨 그림. 닫힌 모습은 local)
//   tray     트레이 메뉴
//   overlay  오버레이의 상태들 (녹음·받아쓰는 중·붙여넣음·안내·주의·오류). 테마와 관계없이 한 색이라 테마 이름이 붙지 않는다
//   a11y     설정 창의 UI 자동화 트리(스크린리더가 읽는 이름·도움말)를 a11y.txt로. 펼친 상태도 따로:
//            받은 모델(a11y-models.txt), 원격 서버 카드와 찾은 서버(a11y-servers.txt, 실제 LAN에서 찾음), 코드 칸(a11y-pair.txt)
//
// 파일 이름: <장면>[-<단계>]-<Light|Dark>.png (오버레이는 overlay-<상태>.png)

#:project ../app/Voxt/Voxt.csproj
#:property TargetFramework=net10.0-windows
#:property OutputType=WinExe
#:property AssemblyName=voxt-preview
#:property UseWPF=true
#:property UseWindowsForms=true
#:property ImplicitUsings=disable
#:property PublishAot=false
#:property NoWarn=$(NoWarn);WFO0003;WPF0001

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Text;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Voxt.Audio;
using Voxt.Input;
using Voxt.Output;
using Voxt.Platform;
using Voxt.Presentation;
using Voxt.Server;
using Voxt.UI;

namespace Voxt;

public static class Program
{
    private static readonly string[] AllScenes = ["local", "remote", "pending", "status", "choose", "update", "icon", "caption", "combo", "tray", "overlay", "a11y"];
    private static readonly string[] Themes = ["Light", "Dark"];

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("사용법: dotnet run tools/preview.cs -- <출력 폴더> [" + string.Join("|", AllScenes) + "]...");
            return 2;
        }
        var outDir = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(outDir);
        var scenes = args.Length > 1 ? args[1..] : AllScenes;
        var unknown = scenes.Except(AllScenes).ToList();
        if (unknown.Count > 0)
        {
            Console.Error.WriteLine($"모르는 장면: {string.Join(", ", unknown)}");
            return 2;
        }

        int exit = 0;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Dispatcher.BeginInvoke(async () =>
        {
            try
            {
                foreach (var scene in scenes) await RunScene(scene, outDir);
                Console.WriteLine($"저장함: {outDir}");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                exit = 1;
            }
            app.Shutdown();
        });
        app.Run();
        return exit;
    }

    private static async Task RunScene(string scene, string outDir)
    {
        if (scene == "tray")
        {
            await Tray(outDir);
            return;
        }
        if (scene == "icon")
        {
            WriteIco(outDir);
            return;
        }
        if (scene == "overlay")
        {
            await Overlay(outDir);
            return;
        }
        foreach (var theme in Themes)
        {
            if (scene == "a11y" && theme == "Dark") break; // 테마와 관계없다
            var (w, updater, controller, server, settings) = await OpenSettings(remote: scene == "remote", dark: theme == "Dark", off: scene == "choose");
            var vm = (SettingsViewModel)w.DataContext;
            void SetServerStatus(ServerStatus status)
            {
                server.SetStatus(default, status);
                vm.RefreshModelLock();
            }
            var page = (ScrollViewer)w.FindName("Scroller");
            string File(string step = "") => Path.Combine(outDir, $"{scene}{(step == "" ? "" : "-" + step)}-{theme}.png");
            try
            {
                switch (scene)
                {
                    case "local":
                    {
                        Snap(page, File());
                        ((SettingExpander)w.FindName("Advanced")).IsExpanded = true;
                        ((SettingExpander)w.FindName("Maintenance")).IsExpanded = true;
                        await Settle(1500); // 받은 모델 확인 (미리보기에는 서버 실행 파일이 없어 실패) 뒤에 목록을 넣는다
                        var installed = ((SettingsViewModel)w.DataContext).InstalledModels;
                        var models = new InstalledModels("2.0", [new("2.0", 2_290_000_000), new("nano", 610_000_000)]);
                        installed.Show(models, null);
                        await Settle();
                        page.ScrollToEnd();
                        await Settle();
                        Snap(page, File("advanced"));
                        // "지우기"를 한 번 누른 뒤: 한 번 더 눌러 확인
                        installed.Items.Single(item => item.Name == "nano").DeleteCommand.Execute(null);
                        await Settle();
                        page.ScrollToEnd();
                        await Settle();
                        Snap(page, File("delete"));
                        break;
                    }
                    case "remote":
                        // 원격 서버가 준비됨: 모델 칸에서 서버의 모델을 고른다
                        SetServerStatus(new ServerStatus(ServerState.Ready, "준비됨", "CohereLabs/cohere-transcribe-2.0", "webgpu"));
                        await Settle();
                        Snap(page, File());
                        vm.Server.IsExpanded = true;
                        await Settle();
                        Snap(page, File("expanded"));
                        // 유형 칸에서 "이 PC"를 고름 → 받기 확인 (서버 목록 대신). Esc로 원격 그대로
                        vm.Server.ServerKindIndex = 0;
                        await Settle();
                        Snap(page, File("local"));
                        // 이 컴퓨터에서 voxt 서버가 이미 돌고 있음을 찾은 뒤: 원격으로 연결하라는 안내 (가짜 찾기 결과)
                        vm.Server.LocalServerHint = vm.Server.Search.LocalServerHint(new DiscoveredServer("맥미니._voxt._tcp.local", "맥미니", null, System.Net.IPAddress.Parse("192.168.0.10"), 8765, "2.0", null) { IsLocal = true });
                        await Settle();
                        Snap(page, File("local-server"));
                        vm.Server.HandleEscape();
                        await Settle();
                        // "연결 끊기"를 한 번 누른 뒤: 한 번 더 눌러 확인
                        vm.Server.Search.Items.Single().ConnectCommand.Execute(null);
                        await Settle();
                        Snap(page, File("disconnect"));
                        break;
                    case "pending":
                    {
                        vm.Server.ServerKindIndex = 1; // 원격 서버
                        await Settle();
                        Snap(page, File());
                        // "명령 복사"를 누른 뒤: 기다리기는 돌리지 않고(실제 서버에 보내지 않게) 명령과 남은 시간만 보인다
                        var invite = new ServerInvite((_, _, _) => throw new InvalidOperationException(),
                            _ => Task.FromResult<IReadOnlyList<DiscoveredServer>>([]));
                        vm.Server.Invite.Show(invite, open: true);
                        await Settle();
                        Snap(page, File("invite"));
                        // 찾은 서버에서 "연결"을 누른 뒤: 짧은 명령과 코드 칸 (위의 비밀값을 쓰므로 실제 서버에 보내지 않는다)
                        vm.Server.Invite.Show(invite, open: false);
                        vm.Server.Pairing.BeginPairing(new Uri("http://192.168.0.10:8765/"), "Mac", invite);
                        await Settle();
                        Snap(page, File("pair"));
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
                            await Settle();
                            Snap(page, File(step));
                        }
                        break;
                    case "choose":
                    {
                        // 미리보기 폴더에는 서버 실행 파일이 없어 model-status 대신 답을 넣는다 (받다 만 1.2GB가 남은 2.0)
                        vm.Server.LocalModel = new LocalModelStatus("2.0", false, 1_200_000_000, []);
                        vm.Server.LocalModelKey = "2.0|auto";
                        SetServerStatus(new ServerStatus(ServerState.Off, "받아쓸 곳을 고르지 않음"));
                        await Settle();
                        Snap(page, File("first"));
                        // 대화 상자: 설정 창처럼 화면 밖에, 활성화 없이 (ShowDialog는 화면에 뜨고 멈추므로 Show)
                        var choice = new ServerChoiceViewModel("2.0")
                        {
                            Model20Text = "정확합니다. CPU가 넉넉한 데스크톱에 · 2.3GB 받기",
                            ModelNanoText = "가볍고 빠릅니다. 노트북에 · 이미 받아 둠, 바로 시작",
                        };
                        var dialog = new ServerChoiceDialog(choice, theme == "Dark");
                        dialog.ShowActivated = false;
                        dialog.ShowInTaskbar = false;
                        dialog.WindowStartupLocation = WindowStartupLocation.Manual;
                        dialog.Left = -10000;
                        dialog.Top = -10000;
                        dialog.Show();
                        await Settle();
                        Snap((FrameworkElement)dialog.FindName("Root"), File("dialog"), w.Background);
                        // 이 컴퓨터에서 voxt 서버가 이미 돌고 있음을 찾은 뒤 (가짜 찾기 결과)
                        choice.LocalServerHint = vm.Server.Search.LocalServerHint(new DiscoveredServer("맥미니._voxt._tcp.local", "맥미니", null, System.Net.IPAddress.Parse("192.168.0.10"), 8765, "2.0", null) { IsLocal = true });
                        await Settle();
                        Snap((FrameworkElement)dialog.FindName("Root"), File("dialog-local-server"), w.Background);
                        choice.LocalServerHint = Hint.Empty;
                        choice.ChooseLocalCommand.Execute(null); // "이 PC에서"를 누른 뒤: 받을 모델 고르기
                        await Settle();
                        Snap((FrameworkElement)dialog.FindName("Root"), File("dialog-model"), w.Background);
                        dialog.Close();
                        // 대화 상자 뒤에 어둡게 덮인 설정 창
                        var dim = (FrameworkElement)w.FindName("Dim");
                        dim.Visibility = Visibility.Visible;
                        await Settle();
                        Snap((FrameworkElement)w.FindName("Frame"), File("dim"));
                        dim.Visibility = Visibility.Collapsed;
                        // 유형 칸에서 "이 PC"를 고름 → 받기 확인
                        vm.Server.ServerKindIndex = 0;
                        var card = (SettingExpander)w.FindName("ServerCard");
                        await Settle();
                        page.ScrollToVerticalOffset(card.TranslatePoint(new Point(), (UIElement)page.Content).Y - 120);
                        await Settle();
                        Snap(page, File("confirm"));
                        vm.Server.WantLocal = false;
                        page.ScrollToTop();
                        // 받기 → 받는 중
                        settings.Server.RunLocal = true;
                        SetServerStatus(new ServerStatus(ServerState.Loading, "모델 받는 중 (1.4/2.3GB, 61%)", Downloading: true));
                        await Settle();
                        Snap(page, File("downloading"));
                        SetServerStatus(new ServerStatus(ServerState.Error, "모델 로딩 실패: 디스크 공간이 부족합니다"));
                        await Settle();
                        Snap(page, File("error"));
                        break;
                    }
                    case "update":
                        SetUpdate(vm, updater, UpdatePhase.Available, "0.2.0", 0);
                        await Settle();
                        Snap(page, File("available"));
                        SetUpdate(vm, updater, UpdatePhase.Downloading, "0.2.0", 42);
                        ((SettingExpander)w.FindName("Maintenance")).IsExpanded = true;
                        await Settle();
                        page.ScrollToEnd();
                        await Settle();
                        Snap(page, File("downloading"));
                        break;
                    case "caption":
                        Caption(w, outDir, theme);
                        break;
                    case "combo":
                        await Combo(w, outDir, theme);
                        break;
                    case "a11y":
                    {
                        void Write(string name) => System.IO.File.WriteAllText(Path.Combine(outDir, name), DumpAutomation(w), Encoding.UTF8);
                        Write("a11y.txt"); // 접힌 설정 창 (키캡, 음량 눈금)
                        // 받은 모델 목록 (local 장면과 같은 값)
                        ((SettingExpander)w.FindName("Advanced")).IsExpanded = true;
                        ((SettingExpander)w.FindName("Maintenance")).IsExpanded = true;
                        await Settle(1500);
                        vm.InstalledModels.Show(new InstalledModels("2.0", [new("2.0", 2_290_000_000), new("nano", 610_000_000)]), null);
                        await Settle();
                        Write("a11y-models.txt");
                        // 원격 서버를 골라 펼친 카드: 같은 네트워크의 서버 목록, 그리고 "연결"을 누른 뒤의 코드 칸
                        // (서버 목록은 실제 LAN에서 찾으므로 찾은 서버가 없으면 목록 항목은 덤프에 없다)
                        vm.Server.ServerKindIndex = 1;
                        vm.Server.IsExpanded = true;
                        await Settle(3000);
                        Write("a11y-servers.txt");
                        var invite = new ServerInvite((_, _, _) => throw new InvalidOperationException(),
                            _ => Task.FromResult<IReadOnlyList<DiscoveredServer>>([]));
                        vm.Server.Pairing.BeginPairing(new Uri("http://192.168.0.10:8765/"), "Mac", invite);
                        await Settle();
                        Write("a11y-pair.txt");
                        break;
                    }
                }
            }
            finally
            {
                w.Close();
            }
        }
    }

    /// <summary>설정 창을 화면 밖에 활성화 없이 띄운다. 설정 파일은 임시 폴더에 새로 만든다.</summary>
    private static async Task<(SettingsWindow, Updater, DictationService, ServerHost, AppSettings)> OpenSettings(bool remote, bool dark, bool off = false)
    {
        var path = Path.Combine(Path.GetTempPath(), "voxt-preview", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.Delete(path);
        var settings = SettingsStore.Load(path, out _);
        if (off) settings.Server.RunLocal = false;
        if (remote)
        {
            settings.Server.Url = "http://192.168.0.10:8765";
            settings.Server.Name = "Mac";
        }
        var service = new SettingsService(settings, path, TimeSpan.Zero);
        var client = new TranscriptionClient();
        var discovery = new ServerDiscovery(new DnsSdBrowser());
        var server = new ServerHost(settings.Server, client, new JobObjectLauncher(), discovery);
        var hotkey = Hotkey.Parse(settings.Hotkey);
        var machine = new HotkeyStateMachine(hotkey, settings.HoldThresholdMs);
        var dispatcher = new WpfDispatcher(Dispatcher.CurrentDispatcher);
        var overlay = new OverlayPresenter(new OverlayWindow(), dispatcher);
        var updater = new Updater(dispatcher, typeof(App).Assembly.GetName().Version);
        var microphones = new WasapiMicrophones();
        var paster = new ClipboardPaster();
        var controller = new DictationService(service, machine, hotkey, server, discovery, client, new AudioRecorder(), microphones, paster,
            overlay, HiddenTray(), dispatcher);
        // 단축키 훅은 걸지 않는다 (미리보기에서 키보드를 가로채지 않게): 맨 위 카드는 "등록되지 않음" 안내를 보인다
        var viewModel = new SettingsViewModel(service, controller, updater,
            new Autostart(@"C:\voxt-preview\voxt.exe", @"Software\voxt-preview"),
            new WindowsShell(), new WindowsAppPaths(), overlay, dispatcher,
            () => null, () => "미리보기에서는 단축키를 등록하지 않습니다",
            microphones, new WasapiRecorderFactory(), () => { }, () => { },
            typeof(App).Assembly.GetName().Version?.ToString(3) ?? "?", new WindowsClipboard(paster));
        var w = new SettingsWindow(service, viewModel, null)
        {
            PromptOnOpen = false,
            ShowActivated = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -10000,
            Top = 0,
            Height = 2400, // 스크롤 없이 한 장에 담기게
        };
        w.Closed += (_, _) => overlay.Dispose();
        w.ApplyPaper(dark);
        w.Show();
        await Settle(500);
        return (w, updater, controller, server, settings);
    }

    /// <summary>여러 크기의 PNG를 담은 .ico (Windows Vista부터 읽는다).</summary>
    private static void WriteIco(string outDir)
    {
        int[] sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
        var images = new List<byte[]>();
        foreach (int size in sizes)
        {
            using var bmp = TrayIcon.DrawKey(size);
            using var ms = new MemoryStream();
            bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            images.Add(ms.ToArray());
            if (size == 256) System.IO.File.WriteAllBytes(Path.Combine(outDir, "icon-256.png"), ms.ToArray());
        }
        using var file = System.IO.File.Create(Path.Combine(outDir, "voxt.ico"));
        using var w = new BinaryWriter(file);
        w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
            w.Write(images[i].Length); w.Write(offset);
            offset += images[i].Length;
        }
        foreach (var image in images) w.Write(image);
    }

    /// <summary>업데이트 상태를 흉내 낸다 (개발 빌드라 실제로는 Unavailable).</summary>
    private static void SetUpdate(SettingsViewModel vm, Updater u, UpdatePhase phase, string version, int percent)
    {
        typeof(Updater).GetProperty(nameof(Updater.Phase))!.SetValue(u, phase);
        typeof(Updater).GetProperty(nameof(Updater.NewVersion))!.SetValue(u, version);
        typeof(Updater).GetProperty(nameof(Updater.Percent))!.SetValue(u, percent);
        vm.Update.Refresh();
    }

    /// <summary>트레이 아이콘을 알림 영역에 띄우지 않는다 (메뉴 창만 필요).</summary>
    private static TrayIcon HiddenTray() => new(visible: false);

    private static async Task Tray(string outDir)
    {
        var tray = HiddenTray();
        // Open()은 작업 표시줄 위에 띄우고 활성화하므로 쓰지 않고, 같은 창을 화면 밖에 띄운다
        var menu = new TrayFlyout(tray) { ShowActivated = false, Left = -10000, Top = 0 };
        try
        {
            foreach (var theme in Themes)
            {
                bool dark = theme == "Dark";
                Paper.Apply(menu.Resources, dark);
                menu.ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;
                menu.Show();
                await Settle();
                // 창의 맨 바깥 요소: 종이 둘레의 그림자 자리(12px)까지 담긴다. 창 바탕은 투명이라 책상 색을 깐다
                var root = (FrameworkElement)VisualTreeHelper.GetChild(menu, 0);
                Snap(root, Path.Combine(outDir, $"tray-{theme}.png"), (Brush)menu.FindResource("PaperDesk"));
                menu.Hide();
            }
        }
        finally
        {
            menu.Close();
            tray.Dispose();
        }
    }

    /// <summary>
    /// 오버레이: 먼저 화면 밖에 띄워 두면 ShowStatus()가 모니터를 고르고 자리를 옮기지 않는다 (처음 뜰 때만 자리를 잡으므로).
    /// 애니메이션(숨 쉬는 점, 써 내려가는 줄, 빨간 펜 체크)은 잠깐 기다린 한 순간을 찍는다.
    /// </summary>
    private static async Task Overlay(string outDir)
    {
        var window = new OverlayWindow { ShowActivated = false, Left = -10000, Top = 0 };
        window.Show();
        using var overlay = new OverlayPresenter(window, new WpfDispatcher(window.Dispatcher));
        // 오버레이는 여러 앱 위에 뜨므로 중간 밝기의 바탕에 그린다
        var desk = new SolidColorBrush(Color.FromRgb(0xD8, 0xD8, 0xD8));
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
                await Settle(900);
                Snap((FrameworkElement)VisualTreeHelper.GetChild(window, 0), Path.Combine(outDir, $"overlay-{name}.png"), desk);
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>제목 표시줄 단추: 최소화는 올림, 닫기는 올림과 누름. 마우스 없이 템플릿 안의 층을 그 상태로 만든다.</summary>
    private static void Caption(SettingsWindow w, string outDir, string theme)
    {
        var bar = (FrameworkElement)w.FindName("TitleBar");
        var min = (Button)w.FindName("MinimizeButton");
        var close = (Button)w.FindName("CloseButton");
        T Part<T>(Control c, string name) where T : class => (T)c.Template.FindName(name, c);

        Part<FrameworkElement>(min, "Wash").Opacity = 0.09;
        Part<TextBlock>(min, "Glyph").SetResourceReference(TextBlock.ForegroundProperty, "Ink");
        Part<FrameworkElement>(close, "Wash").Opacity = 1;
        Part<TextBlock>(close, "Glyph").Foreground = new SolidColorBrush(Color.FromRgb(0xFB, 0xF8, 0xF1));
        Snap(bar, Path.Combine(outDir, $"caption-hover-{theme}.png"));

        Part<FrameworkElement>(close, "Shade").Opacity = 0.2;
        Part<TextBlock>(close, "Glyph").RenderTransform = new ScaleTransform(0.85, 0.85);
        Snap(bar, Path.Combine(outDir, $"caption-pressed-{theme}.png"));
    }

    /// <summary>
    /// 고르기 목록을 펼친 모습. 팝업을 열면 사용자 화면에 뜨므로(팝업은 화면 안으로 옮겨진다)
    /// 열지 않고 팝업의 내용을 화면 밖 창으로 옮겨 그린다. 가리킨 항목(마우스 올림)은 두 번째 항목에 둔다.
    /// </summary>
    private static async Task Combo(SettingsWindow w, string outDir, string theme)
    {
        var kind = (ComboBox)w.FindName("ServerKindCombo");

        var popup = (System.Windows.Controls.Primitives.Popup)kind.Template.FindName("PART_Popup", kind);
        var list = (FrameworkElement)popup.Child;
        popup.Child = null;
        var host = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false,
            ShowActivated = false, Left = -20000, Top = -20000, SizeToContent = SizeToContent.WidthAndHeight,
            Content = new Border { Padding = new Thickness(0), Child = list, Width = kind.ActualWidth + 20 },
        };
        host.Resources.MergedDictionaries.Add(w.Resources);
        host.Show();
        try
        {
            await Settle();
            var items = kind.Items.OfType<ComboBoxItem>().ToList();
            typeof(ComboBoxItem).GetProperty("IsHighlighted")!.SetValue(items[^1], true);
            await Settle();
            Snap((FrameworkElement)host.Content, Path.Combine(outDir, $"combo-open-{theme}.png"), (Brush)w.FindResource("PaperDesk"));
        }
        finally
        {
            ((Border)host.Content).Child = null;
            host.Close();
            popup.Child = list;
        }
    }

    /// <summary>스크린리더가 보는 컨트롤 트리: 종류, 이름, 도움말, 키보드 포커스, 값.</summary>
    private static string DumpAutomation(Window w)
    {
        var sb = new StringBuilder();
        void Dump(AutomationPeer peer, int depth)
        {
            if (peer.IsControlElement())
            {
                string extra = peer.GetPattern(PatternInterface.Value) is IValueProvider v ? $" value={v.Value}" : "";
                if (peer.GetPattern(PatternInterface.Toggle) is IToggleProvider t) extra += $" toggle={t.ToggleState}";
                sb.AppendLine($"{new string(' ', depth * 2)}[{peer.GetAutomationControlType()}] \"{peer.GetName()}\" help=\"{peer.GetHelpText()}\" " +
                              $"focusable={peer.IsKeyboardFocusable()} enabled={peer.IsEnabled()}{extra}");
            }
            peer.ResetChildrenCache(); // 같은 창을 상태를 바꿔 여러 번 덤프할 때 앞의 자식 목록이 남지 않게
            foreach (var child in peer.GetChildren() ?? []) Dump(child, depth + (peer.IsControlElement() ? 1 : 0));
        }
        Dump(UIElementAutomationPeer.CreatePeerForElement(w), 0);
        return sb.ToString();
    }

    private static Task Settle(int ms = 300) => Task.Delay(ms);

    /// <summary>요소를 PNG로. 배경을 깐다 (투명 창이면 <paramref name="background"/>).</summary>
    private static void Snap(FrameworkElement e, string file, Brush? background = null)
    {
        e.UpdateLayout();
        double w = e.ActualWidth, h = e.ActualHeight;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(w), (int)Math.Ceiling(h), 96, 96, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(background ?? Window.GetWindow(e)!.Background, null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(e)
            {
                Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, e.ActualWidth, e.ActualHeight),
                AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top,
            }, null, new Rect(0, 0, w, h));
        }
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(file);
        encoder.Save(stream);
    }
}
