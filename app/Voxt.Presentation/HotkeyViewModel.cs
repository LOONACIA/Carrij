using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Voxt.Input;

namespace Voxt.Presentation;

public abstract record KeyItem(string Text);
public sealed record KeyPrompt() : KeyItem("새 조합을 누르세요");
public sealed record KeyPlus() : KeyItem("+");
public sealed record Keycap(string Text, bool IsLive) : KeyItem(Text);

/// <summary>허용되지 않은 권한 한 줄: 이름, 쓰는 곳, 그 권한의 시스템 설정을 여는 단추.</summary>
public sealed record PermissionRow(string Name, string Purpose, IRelayCommand Open)
{
    public string OpenName => $"{Name} 허용하기";
}

public sealed partial class HotkeyViewModel : ObservableObject, IDisposable
{
    private const string HoldTapHint = "누른 채 말하고 떼면 끝 · 짧게 눌렀다 떼면 다시 누를 때까지 받아쓰기";
    private const string NoHookHint = "단축키가 등록되지 않아 받아쓸 수 없습니다 · '다시 등록'을 눌러 보세요";

    private readonly PlatformConventions _conventions;
    private readonly DictationService _controller;
    private readonly Func<IHotkeySource?> _hook;
    private readonly Func<string?> _retryHook;
    private readonly Func<IReadOnlyList<HotkeyPermission>> _missing;
    private readonly IShell? _shell;
    private readonly IUiDispatcher _dispatcher;
    private readonly UiTimeout _captureTimeout;
    private readonly UiTimeout _hintReset;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText))]
    public partial bool IsCapturing { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText), nameof(KeysOpacity))]
    public partial bool IsAvailable { get; private set; }

    public string ButtonText => IsCapturing ? "취소" : IsAvailable ? "바꾸기" : "다시 등록";

    /// <summary>운영체제 권한이 없어 단축키를 켜지 못함: 권한마다 "허용하기"를 보인다.</summary>
    [ObservableProperty]
    public partial bool NeedsPermission { get; private set; }

    /// <summary>아직 허용되지 않은 권한. 창으로 돌아올 때마다 다시 묻는다.</summary>
    public ObservableCollection<PermissionRow> Permissions { get; } = [];

    /// <summary>허용하면 운영체제가 앱을 끄고 다시 여는 권한이 있을 때, 다시 열리지 않으면 여는 곳.</summary>
    public string PermissionFooter => $"voxt가 다시 열리지 않으면 {_conventions.ReopenApp}.";

    [ObservableProperty]
    public partial bool ShowsPermissionFooter { get; private set; }
    public double KeysOpacity => IsAvailable ? 1 : 0.4;
    public ObservableCollection<KeyItem> Keys { get; } = [];
    /// <summary>단축키 안내 줄. 보일 때마다 바뀐다고 알린다 (같은 글이어도).</summary>
    public Hint Hint { get; private set; } = Hint.Empty;

    /// <param name="hook">지금의 키보드 훅. 등록에 실패했으면 null.</param>
    /// <param name="retryHook">훅을 다시 건다. 성공하면 null, 실패하면 이유.</param>
    public HotkeyViewModel(DictationService controller, Func<IHotkeySource?> hook, Func<string?> retryHook,
        IUiDispatcher dispatcher, TimeProvider? time = null,
        PlatformConventions? conventions = null, Func<IReadOnlyList<HotkeyPermission>>? missingPermissions = null, IShell? shell = null)
    {
        _missing = missingPermissions ?? (() => []);
        _shell = shell;
        _conventions = conventions ?? PlatformConventions.Windows;
        _controller = controller;
        _hook = hook;
        _retryHook = retryHook;
        _dispatcher = dispatcher;
        time ??= TimeProvider.System;
        _captureTimeout = new(time, dispatcher, TimeSpan.FromSeconds(10), () =>
        {
            CancelCapture();
            ShowHotkeyHint("시간이 지나 입력을 취소했습니다.", error: true);
        });
        _hintReset = new(time, dispatcher, TimeSpan.FromSeconds(6), () =>
        {
            if (!IsCapturing) ShowDefaultHotkeyHint();
        });
        RefreshHotkeyAvailability();
    }

    public void OnWindowActivated()
    {
        if (IsCapturing) return;
        bool needed = NeedsPermission;
        RefreshHotkeyAvailability();
        // 시스템 설정에서 남은 권한을 모두 허용하고 돌아왔으면 바로 다시 등록해 본다
        if (needed && !NeedsPermission && _hook() is null) RetryHook();
    }

    public void OnWindowDeactivated() => CancelCapture();

    public void Refresh()
    {
        if (!IsCapturing) ShowKeys(_controller.Hotkey.Display.Split('+'));
    }

    private void ShowKeys(IReadOnlyList<string> names, bool live = false)
    {
        Keys.Clear();
        if (names.Count == 0)
        {
            Keys.Add(new KeyPrompt());
            return;
        }
        for (int i = 0; i < names.Count; i++)
        {
            if (i > 0) Keys.Add(new KeyPlus());
            Keys.Add(new Keycap(names[i].Trim(), live));
        }
    }

    private void RefreshHotkeyAvailability()
    {
        IsAvailable = _hook() is not null;
        RefreshPermissions();
        if (!_hintReset.IsEnabled) ShowDefaultHotkeyHint();
    }

    private void ShowDefaultHotkeyHint()
    {
        // 권한이 없으면 권한 상자가 안내를 대신한다
        if (NeedsPermission) ShowHotkeyHint("", transient: false);
        else if (_hook() is null) ShowHotkeyHint(NoHookHint, error: true, transient: false);
        else ShowHotkeyHint(HoldTapHint, transient: false);
    }

    private void RetryHook()
    {
        var error = _retryHook();
        RefreshHotkeyAvailability();
        if (error is null) ShowHotkeyHint("단축키를 다시 등록했습니다. 이제 받아쓰기를 시작할 수 있습니다.");
        else ShowHotkeyHint($"다시 등록하지 못했습니다 ({error.TrimEnd('.', ' ')}). 계속되면 voxt를 다시 시작해 보세요.", error: true);
    }

    private void RefreshPermissions()
    {
        var missing = IsAvailable ? [] : _missing();
        // 바뀐 것이 없으면 줄을 다시 만들지 않는다 (포커스가 단추에 있을 수 있다)
        if (!missing.Select(p => p.Name).SequenceEqual(Permissions.Select(r => r.Name)))
        {
            Permissions.Clear();
            foreach (var permission in missing)
                Permissions.Add(new(permission.Name, permission.Purpose, new RelayCommand(() => _shell?.Open(permission.SettingsUri))));
        }
        NeedsPermission = Permissions.Count > 0;
        ShowsPermissionFooter = missing.Any(p => p.QuitsApp);
    }

    [RelayCommand]
    private void ToggleCapture()
    {
        if (IsCapturing)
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
        IsCapturing = true;
        ShowKeys([]);
        ShowHotkeyHint($"보조키 두 개({_conventions.Ctrl}+{_conventions.Win} 등)나 보조키+키 하나({_conventions.Alt}+Caps Lock 등)를 누르고 떼세요 · Esc 취소", transient: false);
        _captureTimeout.Start();
        hook.BeginCapture(
            keys => _dispatcher.Post(() =>
            {
                if (IsCapturing) ShowKeys([.. Hotkey.NamesFor(keys).Select(name => Hotkey.DisplayName(name, _conventions))], live: true);
            }),
            keys => _dispatcher.Post(() => OnCaptureDone(keys)));
    }

    private void OnCaptureDone(IReadOnlyList<int>? keys)
    {
        if (!IsCapturing) return; // 이미 창에서 취소함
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
            ShowHotkeyHint($"{string.Join(" + ", names.Select(name => Hotkey.DisplayName(name, _conventions)))}: {error}", error: true);
        }
    }

    private void CancelCapture()
    {
        if (!IsCapturing) return;
        EndCapture();
        _hook()?.CancelCapture();
    }

    private void EndCapture()
    {
        IsCapturing = false;
        _captureTimeout.Stop();
        IsAvailable = _hook() is not null;
        ShowKeys(_controller.Hotkey.Display.Split('+'));
    }

    /// <param name="transient">true면 잠시 뒤 기본 안내(누르는 방식)로 돌아간다.</param>
    private void ShowHotkeyHint(string text, bool error = false, bool transient = true)
    {
        Hint = new(text, error ? HintTone.Error : HintTone.Normal);
        OnPropertyChanged(nameof(Hint));
        _hintReset.Stop();
        if (transient) _hintReset.Start();
    }

    public void Dispose()
    {
        CancelCapture();
        _captureTimeout.Stop();
        _hintReset.Stop();
    }

    private sealed class UiTimeout(TimeProvider time, IUiDispatcher dispatcher, TimeSpan delay, Action tick)
    {
        private ITimer? _timer;
        public bool IsEnabled => _timer is not null;

        public void Start()
        {
            Stop();
            ITimer? current = null;
            _timer = current = time.CreateTimer(_ => dispatcher.Post(() =>
            {
                // 정지하거나 다시 시작하기 전에 이미 큐에 들어온 콜백은 무시한다.
                if (_timer is null || _timer != current) return;
                Stop();
                tick();
            }), null, delay, Timeout.InfiniteTimeSpan);
        }

        public void Stop()
        {
            _timer?.Dispose();
            _timer = null;
        }
    }
}
