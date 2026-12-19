using Microsoft.Extensions.Time.Testing;
using Carrij.Audio;
using Carrij.Input;
using Carrij.Output;
using Carrij.Presentation;
using Carrij.Client;

namespace Carrij.Tests;

public class RecordingLockTests
{
    [Fact]
    public void Recording_locks_model_server_and_hotkey()
    {
        CheckRecording(remote: false);
        CheckRecording(remote: true);
    }

    private static void CheckRecording(bool remote)
    {
        var settings = new AppSettings { Hotkey = ["Ctrl", "Win"] };
        settings.Server.Model = "nano";
        if (remote)
        {
            settings.Server.Url = "http://127.0.0.1:1";
            settings.Server.Token = "device-token";
            settings.Server.RunLocal = false;
        }
        var time = new FakeTimeProvider();
        var keys = Hotkey.Parse(settings.Hotkey);
        var machine = new HotkeyStateMachine(keys, settings.HoldThresholdMs);
        var ports = new Ports(machine);
        using var service = new SettingsService(settings, ports.SettingsFile, TimeSpan.FromSeconds(1), ports, time);
        using var client = new TranscriptionClient();
        var discovery = new ServerDiscovery(ports);
        using var host = new ServerHost(settings.Server, client, ports, discovery);
        // 원격 서버는 이 앱("1.0")보다 예전: 설정 창 맨 위에 서버 업데이트가 뜬다
        host.SetStatus(default, new(ServerState.Ready, "준비됨", "nano", Version: "0.1.0", UpdateMode: "self"));
        using var dictation = new DictationService(service, machine, keys, host, discovery, client,
            ports, ports, ports, ports, ports, ports, time);
        ports.Pressed += dictation.OnHotkey;
        using var vm = new SettingsViewModel(service, dictation, null, ports, ports, ports, ports, ports,
            () => ports, () => null, ports, ports, () => { }, () => { }, "1.0", ports,
            (_, _) => Task.FromResult<LocalModelStatus?>(new("nano", true, 0, [])), time,
            releaseNotes: _ => Task.FromResult<IReadOnlyList<string>>([]));
        vm.Refresh();
        ports.Press(0xA2); // 왼쪽 Ctrl
        ports.Press(0x5B); // 왼쪽 Win
        Assert.True(dictation.IsRecording);

        if (!remote)
        {
            var before = vm.Transcription.Description;
            vm.Transcription.SelectedModel = "2.0";
            Assert.Equal("nano", settings.Server.Model);
            Assert.Equal("nano", vm.Transcription.SelectedModel);
            Assert.NotEmpty(vm.Transcription.Description);
            Assert.NotEqual(before, vm.Transcription.Description);

            vm.Hotkey.ToggleCaptureCommand.Execute(null);
            Assert.False(vm.Hotkey.IsCapturing);
            Assert.Equal(["Ctrl", "Win"], settings.Hotkey);
            Assert.NotEmpty(vm.Hotkey.Hint.Text);
            Assert.Equal(HintTone.Error, vm.Hotkey.Hint.Tone);
            return;
        }

        void AssertRemote()
        {
            Assert.Equal("http://127.0.0.1:1", settings.Server.Url);
            Assert.Equal("device-token", settings.Server.Token);
            Assert.False(settings.Server.RunLocal);
        }

        // 서버 업데이트도 앱 업데이트처럼 녹음 중에는 요청하지 않는다 (서버가 다시 시작해 이 녹음을 받아쓰지 못한다)
        Assert.True(vm.ServerUpdate.NoticeVisible);
        var offered = vm.ServerUpdate.NoticeText;
        vm.ServerUpdate.ApplyCommand.Execute(null);
        Assert.Equal(offered, vm.ServerUpdate.NoticeText);
        Assert.True(vm.ServerUpdate.ButtonEnabled);

        // 원격 → 이 PC: 유형 칸에서 고르면 모델이 있어 바로 바꾸려 하고, 받기 확인 줄의 "받기"/"시작"도 서버를 바꾸는 곳
        vm.Server.ServerKindIndex = 0;
        AssertRemote();
        Assert.False(string.IsNullOrWhiteSpace(vm.Server.ServerNotice));
        vm.Server.ServerNotice = null;
        vm.Server.ConfirmLocalCommand.Execute(null);
        AssertRemote();
        Assert.False(string.IsNullOrWhiteSpace(vm.Server.ServerNotice));
        vm.Server.IsExpanded = true;
        for (int i = 0; i < 2; i++)
        {
            Assert.Single(vm.Server.Search.Items).ConnectCommand.Execute(null);
            AssertRemote();
            Assert.NotEmpty(vm.Server.Search.SearchHint.Text);
        }
    }

    private sealed class Ports(HotkeyStateMachine machine) : IHotkeySource, IAudioRecorder, IAudioRecorderFactory,
        IMicrophones, ITextOutput, IOverlay, ITrayStatus, IUiDispatcher, IClipboard, IAppPaths, IAutostart, IShell,
        IServerBrowser, IServerProcessLauncher
    {
        public event Action<HotkeyAction, string?>? Pressed;
        public void Press(int vk)
        {
            var result = machine.OnKey(vk, true, 100);
            if (result.Action != HotkeyAction.None) Pressed?.Invoke(result.Action, result.Reason);
        }

        public void Start() { }
        public void Reinstall() { }
        public void BeginCapture(Action<IReadOnlyList<int>> progress, Action<IReadOnlyList<int>?> done) { }
        public void CancelCapture() { }
        public void Dispose() { }
        public bool CheckAccess() => true;
        public void Post(Action action) => action();

        public event Action<float>? Level { add { } remove { } }
        public event Action<string>? Failed { add { } remove { } }
        public bool IsRecording { get; private set; }
        public string? DeviceName => null;
        public bool FellBackToDefault => false;
        public void Start(MicrophoneSettings? microphone) => IsRecording = true;
        public void Cancel() => IsRecording = false;
        public Task<RecordedAudio> StopAsync() => throw new NotSupportedException();
        public IAudioRecorder Create(bool keepSamples) => throw new NotSupportedException();
        public IReadOnlyList<AudioDevice> ListCapture() => [];
        public AudioDevice? GetDefaultCapture() => null;
        public Task<PasteResult> PasteAsync(string text, PasteSettings settings) => throw new NotSupportedException();
        public bool TrySetText(string text) => throw new NotSupportedException();

        public void ShowStatus(OverlayKind kind, string message, string? detail, TimeSpan? autoHide) { }
        public void SetDetail(string detail) { }
        public void SetLevel(float level) { }
        public void HideNow() { }
        public void SetStatus(string status) { }
        public void ShowNotice(string title, string text) { }
        public string SettingsFile => Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        public string DataDirectory => throw new NotSupportedException();
        public string LogDirectory => throw new NotSupportedException();
        public void Open(string path) => throw new NotSupportedException();
        public AutostartState GetState() => AutostartState.Off;
        public string Command => "";
        public void Enable() => throw new NotSupportedException();
        public void Disable() => throw new NotSupportedException();
        public IDisposable Browse(string type, Action<string, ServiceInstance?> callback) => throw new NotSupportedException();
        public Task<ServiceInstance?> ResolveAsync(string instance, TimeSpan timeout, CancellationToken ct) => throw new NotSupportedException();
        public IServerProcess Start(string exe, IReadOnlyList<string> args, string directory,
            IReadOnlyDictionary<string, string> environment, Action<string> stdout, Action<string> stderr) => throw new NotSupportedException();
    }
}
