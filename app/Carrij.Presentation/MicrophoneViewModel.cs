using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Carrij.Audio;

namespace Carrij.Presentation;

public sealed class MicrophoneOption(string label, AudioDevice? device)
{
    public string Label { get; } = label;
    public AudioDevice? Device { get; } = device;

    // PaperCombo의 닫힌 면은 DisplayMemberPath의 템플릿 선택기를 쓰지 않는다.
    public override string ToString() => Label;
}

public sealed partial class MicTick(bool isLong) : ObservableObject
{
    public bool IsLong { get; } = isLong;
    [ObservableProperty] private bool _isLit;
}

public sealed class MicrophoneViewModel(SettingsService settings, DictationService dictation,
    IMicrophones microphones, IAudioRecorderFactory factory, IUiDispatcher dispatcher, TimeProvider time)
    : ObservableObject, IDisposable
{
    private MicrophoneSettings Chosen => settings.Current.Microphone;
    private IReadOnlyList<AudioDevice> _activeMics = [];
    private IAudioRecorder? _micTest;
    private ITimer? _micTestTimeout;

    public ObservableCollection<MicrophoneOption> Options { get; } = [];
    private MicrophoneOption? _selectedOption;
    public MicrophoneOption? SelectedOption
    {
        get => _selectedOption;
        set
        {
            if (!SetProperty(ref _selectedOption, value) || value is null) return;
            var device = value.Device;
            if (device?.Id == Chosen.Id) return;
            dictation.SetMicrophone(device, announce: false);
            if (IsTesting) StartMicTest();
        }
    }

    public void Refresh()
    {
        if (!Options.Any(o => o.Device?.Id == Chosen.Id) && AudioDeviceResolver.Resolve(Chosen, _activeMics) is null)
            RefreshMicrophones();
        else
        {
            SelectMicrophone();
            if (!IsTesting) ShowMicStatus();
        }
    }

    public void RefreshMicrophones()
    {
        _activeMics = dictation.SafeListMicrophones();
        string? defaultName = null;
        try
        {
            defaultName = microphones.GetDefaultCapture()?.Name;
        }
        catch (Exception)
        {
            // 기본 장치 이름은 표시용
        }
        Options.Clear();
        var label = UiText.Current.DefaultMicrophone;
        Options.Add(new(defaultName is null ? label : UiText.Current.CurrentMic(label, defaultName), null));
        foreach (var device in _activeMics) Options.Add(new(device.Name, device));
        var chosen = Chosen;
        if (chosen.Id is not null && AudioDeviceResolver.Resolve(chosen, _activeMics) is null)
        {
            var name = chosen.Name ?? chosen.Id;
            Options.Add(new(UiText.Current.DisconnectedMic(name), new AudioDevice(chosen.Id, name)));
        }
        SelectMicrophone();
        if (!IsTesting) ShowMicStatus();
    }

    private void SelectMicrophone()
    {
        // USB 포트를 바꿔 이름으로 찾은 장치의 새 ID는 표시만 하고 저장하지 않는다.
        var id = AudioDeviceResolver.Resolve(Chosen, _activeMics)?.Id ?? Chosen.Id;
        SetProperty(ref _selectedOption, Options.FirstOrDefault(o => o.Device?.Id == id), nameof(SelectedOption));
    }

    /// <summary>마이크 안내 줄. 보일 때마다 바뀐다고 알린다 (같은 글이어도).</summary>
    public Hint Hint { get; private set; } = Hint.Empty;

    private void ShowMicStatus()
    {
        var chosen = Chosen;
        bool fallback = chosen.Id is not null && AudioDeviceResolver.Resolve(chosen, _activeMics) is null;
        ShowMicHint(fallback ? UiText.Current.MicFallback(chosen.Name ?? UiText.Current.UnknownDevice) : "",
            warning: fallback);
    }

    private void ShowMicHint(string text, bool warning = false)
    {
        Hint = new(text, warning ? HintTone.Warning : HintTone.Normal);
        OnPropertyChanged(nameof(Hint));
    }

    public const int TickCount = 48;
    public IReadOnlyList<MicTick> Ticks { get; } = Enumerable.Range(0, TickCount)
        .Select(i => new MicTick(i % 5 == 0)).ToArray();

    private int _litTicks;
    public int LitTicks => _litTicks;

    private void SetMicLevel(double level)
    {
        int lit = (int)Math.Round(Math.Clamp(level, 0, 1) * TickCount);
        if (lit == LitTicks) return;
        for (int i = Math.Min(lit, LitTicks); i < Math.Max(lit, LitTicks); i++)
            Ticks[i].IsLit = i < lit;
        SetProperty(ref _litTicks, lit, nameof(LitTicks));
    }

    public bool IsTesting
    {
        get => _micTest is not null;
        set
        {
            if (value == IsTesting) return;
            if (value) StartMicTest();
            else StopMicTest();
        }
    }

    public string TestButtonText => IsTesting ? UiText.Current.Stop : UiText.Current.Test;

    private void NotifyTestState()
    {
        OnPropertyChanged(nameof(IsTesting));
        OnPropertyChanged(nameof(TestButtonText));
    }

    private void StartMicTest()
    {
        StopMicTest(uncheck: false);
        var recorder = factory.Create(keepSamples: false);
        recorder.Level += level => dispatcher.Post(() =>
        {
            if (_micTest == recorder) SetMicLevel(level);
        });
        recorder.Failed += message => dispatcher.Post(() =>
        {
            if (_micTest != recorder) return;
            StopMicTest();
            ShowMicHint(message, warning: true);
        });
        try
        {
            recorder.Start(Chosen);
        }
        catch (RecorderException ex)
        {
            recorder.Dispose();
            ShowMicHint(ex.Message, warning: true);
            // 테스트 단추를 눌러 부른 것이면 바인딩이 값을 쓰는 중이라, 꺼진 상태 알림을 미뤄야 단추가 따라 꺼진다
            dispatcher.Post(NotifyTestState);
            return;
        }
        _micTest = recorder;
        ShowMicHint(recorder.FellBackToDefault
            ? UiText.Current.TestFallback(recorder.DeviceName)
            : UiText.Current.TestMic(recorder.DeviceName), warning: recorder.FellBackToDefault);
        _micTestTimeout = time.CreateTimer(_ => dispatcher.Post(() =>
        {
            if (_micTest == recorder) StopMicTest();
        }), null, TimeSpan.FromSeconds(30), Timeout.InfiniteTimeSpan);
        NotifyTestState();
    }

    private void StopMicTest(bool uncheck = true)
    {
        _micTestTimeout?.Dispose();
        _micTestTimeout = null;
        var recorder = _micTest;
        _micTest = null;
        if (recorder is not null)
        {
            recorder.Cancel();
            recorder.Dispose();
            ShowMicStatus();
        }
        SetMicLevel(0);
        if (uncheck) NotifyTestState();
    }

    public void Dispose() => StopMicTest(uncheck: false);
}
