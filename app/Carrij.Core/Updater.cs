using Velopack;
using Velopack.Sources;

namespace Carrij;

public enum UpdatePhase
{
    /// <summary>설치 파일로 설치한 것이 아니다 (개발 빌드). 확인하지 않는다.</summary>
    Unavailable,
    Idle,
    Checking,
    UpToDate,
    Available,
    Downloading,
    /// <summary>받아 두었다. 끝내면 적용하고 다시 시작한다.</summary>
    Ready,
    Failed,
}

/// <summary>
/// GitHub Release에서 새 버전을 확인하고, 사용자가 누르면 받아서 다시 시작한다 (설계 §7.2). 저절로 바꾸지는 않는다.
/// 상태가 바뀌면 UI 스레드에서 <see cref="Changed"/>를 알린다.
/// </summary>
public sealed class Updater
{
    public const string RepoUrl = "https://github.com/LOONACIA/Carrij";

    private readonly UpdateManager? _manager;
    private readonly Version? _appVersion;
    private readonly IUiDispatcher _dispatcher;
    private UpdateInfo? _update;

    public Updater(IUiDispatcher dispatcher, Version? appVersion)
    {
        _dispatcher = dispatcher;
        _appVersion = appVersion;
        try
        {
            var manager = new UpdateManager(new GithubSource(RepoUrl, null, false));
            if (manager.IsInstalled) _manager = manager;
        }
        catch (Exception ex)
        {
            Log.Warn($"업데이트 확인을 준비하지 못함: {ex.Message}");
        }
        Phase = _manager is null ? UpdatePhase.Unavailable : UpdatePhase.Idle;
    }

    public UpdatePhase Phase { get; private set; }
    public string CurrentVersion => _manager?.CurrentVersion?.ToString() ?? _appVersion?.ToString(3) ?? "?";
    public string? NewVersion { get; private set; }
    public int Percent { get; private set; }
    public string? Error { get; private set; }
    /// <summary>새 버전의 릴리스 노트 요약 (화면 언어). 받지 못했으면 빈 목록.</summary>
    public IReadOnlyList<string> Notes { get; private set; } = [];
    public string? NotesUrl => NewVersion is null ? null : ReleaseNotes.PageUrl(NewVersion);

    /// <summary>원격 서버를 업데이트하면 갈 버전: 이 앱과 최신 릴리스 중 새것 (서버는 최신 릴리스를 받는다).</summary>
    public static string ServerTarget(string appVersion, string? latest) =>
        latest is not null && Client.ServerVersion.IsOlder(appVersion, latest) ? latest : appVersion;

    private DateTime? _lastChecked;

    public event Action? Changed;

    private void Set(UpdatePhase phase)
    {
        Phase = phase;
        if (_dispatcher.CheckAccess()) Changed?.Invoke();
        else _dispatcher.Post(() => Changed?.Invoke());
    }

    /// <summary>새 버전이 있는지 확인한다. 받는 중이거나 받아 둔 뒤에는 하지 않는다.</summary>
    public async Task CheckAsync()
    {
        if (_manager is null || Phase is UpdatePhase.Checking or UpdatePhase.Downloading or UpdatePhase.Ready) return;
        Set(UpdatePhase.Checking);
        try
        {
            _update = await _manager.CheckForUpdatesAsync();
            var version = _update?.TargetFullRelease.Version.ToString();
            if (version is not null && version != NewVersion) Notes = await ReleaseNotes.FetchAsync(version);
            NewVersion = version;
            _lastChecked = DateTime.UtcNow;
            if (_update is not null) Log.Info($"새 버전 {NewVersion} (지금 {CurrentVersion})");
            Set(_update is null ? UpdatePhase.UpToDate : UpdatePhase.Available);
        }
        catch (Exception ex)
        {
            // 네트워크가 없을 때 흔하다: 알림 없이 다음 확인을 기다린다
            Log.Warn($"업데이트 확인 실패: {ex.Message}");
            Error = UiText.Current.UpdateCheckFailed;
            Set(UpdatePhase.Failed);
        }
    }

    /// <summary>확인한 적이 없거나 <paramref name="maxAge"/>보다 오래됐으면 확인한다 (설정 창을 열 때).</summary>
    public Task CheckIfStaleAsync(TimeSpan maxAge) =>
        Phase is UpdatePhase.Idle or UpdatePhase.Failed || _lastChecked is { } last && DateTime.UtcNow - last > maxAge
            ? CheckAsync() : Task.CompletedTask;

    /// <summary>새 버전을 받는다. 다 받으면 <see cref="UpdatePhase.Ready"/>.</summary>
    public async Task DownloadAsync()
    {
        if (_manager is null || _update is null || Phase != UpdatePhase.Available && Phase != UpdatePhase.Failed) return;
        Percent = 0;
        Set(UpdatePhase.Downloading);
        try
        {
            await _manager.DownloadUpdatesAsync(_update, p =>
            {
                if (p == Percent) return;
                Percent = p;
                Set(UpdatePhase.Downloading);
            });
            Log.Info($"새 버전 {NewVersion}을 받음");
            Set(UpdatePhase.Ready);
        }
        catch (Exception ex)
        {
            Log.Warn($"업데이트 받기 실패: {ex.Message}");
            Error = UiText.Current.UpdateDownloadFailed;
            Set(UpdatePhase.Failed);
        }
    }

    /// <summary>이 프로세스가 끝나면 받아 둔 버전을 적용하고 다시 실행하도록 맡긴다. 부른 쪽이 앱을 정상 종료한다.</summary>
    public void ApplyAfterExit()
    {
        if (_manager is null || _update is null || Phase != UpdatePhase.Ready) return;
        Log.Info($"끝나면 {NewVersion}으로 업데이트하고 다시 시작");
        _manager.WaitExitThenApplyUpdates(_update.TargetFullRelease, silent: false, restart: true, []);
    }
}
