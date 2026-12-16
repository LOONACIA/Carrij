#!/usr/bin/env dotnet
// voxt 화면 미리보기 (AGENTS.md "검증"): 앱 창을 사용자 화면에 보이지 않게(화면 밖, 활성화 없이) 띄우고
// 밝은·어두운 테마로 그려 PNG로 저장한다. 실제 앱·서버·트레이 아이콘은 띄우지 않는다.
// .NET file-based app: 앱 프로젝트를 참조해 앱의 코드·화면·글꼴을 그대로 쓴다 (앱의 InternalsVisibleTo에 voxt-preview).
//
//   dotnet run tools/preview.cs -- <출력 폴더> [장면...]
//
// 장면 (생략하면 전부):
//   local    설정 창, 이 PC 서버. 세부 조정을 펼쳐 맨 아래까지
//   remote   설정 창, 원격 서버에 연결해 둔 상태. 서버 카드를 펼친 모습
//   pending  "원격 서버"를 골랐지만 아직 페어링하지 않은 상태
//   status   설정 창 맨 위 카드의 서버 상태: 이 PC 서버가 모델을 받는 중, 준비됨, 오류
//   caption  제목 표시줄 단추의 올림·누름 (닫기 포함)
//   tray     트레이 메뉴
//   overlay  오버레이의 상태들 (녹음·받아쓰는 중·붙여넣음·안내·주의·오류). 테마와 관계없이 한 색이라 테마 이름이 붙지 않는다
//   a11y     설정 창의 UI 자동화 트리(스크린리더가 읽는 이름·도움말)를 a11y.txt로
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
using System.Reflection;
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
using Voxt.Server;
using Voxt.UI;

namespace Voxt;

public static class Program
{
    private static readonly string[] AllScenes = ["local", "remote", "pending", "status", "caption", "tray", "overlay", "a11y"];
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
        if (scene == "overlay")
        {
            await Overlay(outDir);
            return;
        }
        foreach (var theme in Themes)
        {
            if (scene == "a11y" && theme == "Dark") break; // 테마와 관계없다
            var w = await OpenSettings(remote: scene == "remote", dark: theme == "Dark");
            var page = (ScrollViewer)w.FindName("Scroller");
            string File(string step = "") => Path.Combine(outDir, $"{scene}{(step == "" ? "" : "-" + step)}-{theme}.png");
            try
            {
                switch (scene)
                {
                    case "local":
                        Snap(page, File());
                        ((SettingExpander)w.FindName("Advanced")).IsExpanded = true;
                        await Settle();
                        page.ScrollToEnd();
                        await Settle();
                        Snap(page, File("advanced"));
                        break;
                    case "remote":
                        Snap(page, File());
                        ((SettingExpander)w.FindName("ServerCard")).IsExpanded = true;
                        await Settle();
                        Snap(page, File("expanded"));
                        break;
                    case "pending":
                        ((ComboBox)w.FindName("ServerKindCombo")).SelectedIndex = 1; // 원격 서버
                        await Settle();
                        Snap(page, File());
                        break;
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
                            SetServerStatus(w, status);
                            await Settle();
                            Snap(page, File(step));
                        }
                        break;
                    case "caption":
                        Caption(w, outDir, theme);
                        break;
                    case "a11y":
                        System.IO.File.WriteAllText(Path.Combine(outDir, "a11y.txt"), DumpAutomation(w), Encoding.UTF8);
                        break;
                }
            }
            finally
            {
                w.Close();
            }
        }
    }

    /// <summary>설정 창을 화면 밖에 활성화 없이 띄운다. 설정 파일은 임시 폴더에 새로 만든다.</summary>
    private static async Task<SettingsWindow> OpenSettings(bool remote, bool dark)
    {
        var path = Path.Combine(Path.GetTempPath(), "voxt-preview", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.Delete(path);
        var settings = SettingsStore.Load(path, out _);
        if (remote)
        {
            settings.Server.Url = "http://192.168.0.10:8765";
            settings.Server.Name = "Mac";
        }
        var service = new SettingsService(settings, path, TimeSpan.Zero);
        var client = new TranscriptionClient();
        var server = new ServerHost(settings.Server, client);
        var hotkey = Hotkey.Parse(settings.Hotkey);
        var machine = new HotkeyStateMachine(hotkey, settings.HoldThresholdMs);
        var controller = new DictationController(service, machine, hotkey, server, client, new AudioRecorder(), new ClipboardPaster(),
            new OverlayWindow(), HiddenTray(), Dispatcher.CurrentDispatcher);
        // 단축키 훅은 걸지 않는다 (미리보기에서 키보드를 가로채지 않게): 맨 위 카드는 "등록되지 않음" 안내를 보인다
        var w = new SettingsWindow(service, controller, () => null, () => "미리보기에서는 단축키를 등록하지 않습니다",
            new Autostart(@"C:\voxt-preview\voxt.exe", @"Software\voxt-preview"),
            _ => { }, () => { }, () => { }, () => { }, null)
        {
            ShowActivated = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -10000,
            Top = 0,
            Height = 2400, // 스크롤 없이 한 장에 담기게
        };
        w.ApplyPaper(dark);
        w.Show();
        await Settle(500);
        return w;
    }

    /// <summary>ServerHost의 상태를 바꾸고(이벤트는 받는 쪽이 없다) 설정 창을 새로 그린다.</summary>
    private static void SetServerStatus(SettingsWindow w, ServerStatus status)
    {
        var controller = typeof(SettingsWindow).GetField("_controller", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(w)!;
        var server = (ServerHost)typeof(DictationController).GetField("_server", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(controller)!;
        typeof(ServerHost).GetProperty(nameof(ServerHost.Status))!.SetValue(server, status);
        w.RefreshModelLock();
    }

    /// <summary>트레이 아이콘을 알림 영역에 띄우지 않는다 (메뉴 창만 필요).</summary>
    private static TrayIcon HiddenTray()
    {
        var tray = new TrayIcon();
        var icon = typeof(TrayIcon).GetField("_icon", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(tray);
        if (icon is System.Windows.Forms.NotifyIcon notify) notify.Visible = false;
        return tray;
    }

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
        var overlay = new OverlayWindow { ShowActivated = false, Left = -10000, Top = 0 };
        overlay.Show();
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
                Snap((FrameworkElement)VisualTreeHelper.GetChild(overlay, 0), Path.Combine(outDir, $"overlay-{name}.png"), desk);
            }
        }
        finally
        {
            overlay.Close();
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
