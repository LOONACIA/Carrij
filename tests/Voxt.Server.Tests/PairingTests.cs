using Voxt.Server.Pairing;

namespace Voxt.Server.Tests;

/// <summary>원격 서버의 보안 경계: 페어링 코드(만료·한 번만·틀린 횟수)와 기기 토큰, 상태 파일 (설계 §6.7).</summary>
public sealed class PairingTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "voxt-test-" + Guid.NewGuid().ToString("N"));
    private double _now = 1_000_000;
    private readonly StateDir _state;

    public PairingTests() => _state = new StateDir(_dir, () => _now);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static string Wrong(string code) => code == "000000" ? "111111" : "000000";

    [Fact]
    public async Task Pairing_issues_a_device_token_that_is_stored_only_as_a_hash()
    {
        await using var s = await TestServer.StartAsync(state: _state);
        var (status, body) = await s.PairAsync(_state.OpenPairing());
        Assert.Equal(200, status);
        Assert.Equal("맥미니", body.GetProperty("server_name").GetString());
        Assert.Equal(_state.ServerId(), body.GetProperty("server_id").GetString());
        var token = body.GetProperty("token").GetString()!;

        Assert.Equal(200, (await s.GetAsync("health", token)).Status);
        Assert.Equal(200, (await s.TranscribeAsync(TestServer.Wav(1), token)).Status);
        Assert.DoesNotContain(token, File.ReadAllText(_state.DevicesFile));
        Assert.Equal(["데스크톱"], _state.Devices().Select(d => d.Name));
        // pair 명령이 기다리는 표시
        Assert.Equal("데스크톱", _state.PairingState()!["used_by"]!.GetValue<string>());
    }

    [Fact]
    public async Task Repairing_replaces_the_previous_entry_and_revokes_its_token()
    {
        await using var s = await TestServer.StartAsync(state: _state);
        var first = (await s.PairAsync(_state.OpenPairing())).Body;
        var other = (await s.PairAsync(_state.OpenPairing(), "노트북")).Body;
        var (status, again) = await s.PairAsync(_state.OpenPairing(), "데스크톱-새이름", first.GetProperty("device_id").GetString());
        Assert.Equal(200, status);
        Assert.Equal(first.GetProperty("device_id").GetString(), again.GetProperty("device_id").GetString());
        Assert.Equal(["노트북", "데스크톱-새이름"], _state.Devices().Select(d => d.Name).Order());
        Assert.Equal(401, (await s.GetAsync("health", first.GetProperty("token").GetString())).Status);
        Assert.Equal(200, (await s.GetAsync("health", again.GetProperty("token").GetString())).Status);
        Assert.Equal(200, (await s.GetAsync("health", other.GetProperty("token").GetString())).Status);

        // 목록에 없는 ID면 새로 더한다
        var tablet = (await s.PairAsync(_state.OpenPairing(), "태블릿", "없는-ID")).Body;
        Assert.NotEqual("없는-ID", tablet.GetProperty("device_id").GetString());
        Assert.Equal(3, _state.Devices().Count);
    }

    [Fact]
    public async Task A_code_works_once_and_only_while_open()
    {
        await using var s = await TestServer.StartAsync(state: _state);
        Assert.Equal("pairing_closed", Type(await s.PairAsync("123456")));
        var code = _state.OpenPairing();
        Assert.Equal(200, (await s.PairAsync($"{code[..3]} {code[3..]}")).Status); // 띄어 써도 받는다
        Assert.Equal("pairing_closed", Type(await s.PairAsync(code)));
    }

    [Fact]
    public async Task A_code_expires_after_five_minutes()
    {
        await using var s = await TestServer.StartAsync(state: _state);
        var code = _state.OpenPairing();
        _now += 5 * 60 + 1;
        Assert.Equal("pairing_expired", Type(await s.PairAsync(code)));
        Assert.Null(_state.PairingState());
    }

    [Fact]
    public async Task An_accepted_invite_secret_works_once_for_thirty_minutes_and_must_be_long()
    {
        await using var s = await TestServer.StartAsync(state: _state);
        const string secret = "K7QW2ZP9MX4RT8VB3HNC";
        _state.AcceptInvite(secret);
        Assert.Equal("pairing_wrong_code", Type(await s.PairAsync(secret[..6])));
        _now += 29 * 60;
        Assert.Equal(200, (await s.PairAsync(secret)).Status);
        Assert.Equal("pairing_closed", Type(await s.PairAsync(secret)));

        _state.AcceptInvite(secret);
        _now += 30 * 60 + 1;
        Assert.Equal("pairing_expired", Type(await s.PairAsync(secret)));

        // 짧거나 기호가 든 값은 열지 않는다 (30분 동안 맞히기 쉬운 값이 되지 않게)
        Assert.Throws<ArgumentException>(() => _state.AcceptInvite("123456"));
        Assert.Throws<ArgumentException>(() => _state.AcceptInvite("K7QW2ZP9MX4RT8VB3HN;"));
        Assert.Null(_state.PairingState());
    }

    [Fact]
    public async Task A_code_is_discarded_after_too_many_wrong_attempts()
    {
        await using var s = await TestServer.StartAsync(state: _state);
        var code = _state.OpenPairing();
        for (int i = 0; i < StateDir.MaxAttempts - 1; i++)
            Assert.Equal("pairing_wrong_code", Type(await s.PairAsync(Wrong(code))));
        Assert.Equal("pairing_locked", Type(await s.PairAsync(Wrong(code))));
        // 맞는 코드도 이제는 안 된다
        Assert.Equal("pairing_closed", Type(await s.PairAsync(code)));
    }

    [Fact]
    public async Task Removing_a_device_from_another_process_takes_effect_without_restart()
    {
        await using var s = await TestServer.StartAsync(state: _state);
        var token = (await s.PairAsync(_state.OpenPairing(), "노트북")).Body.GetProperty("token").GetString();
        Assert.Equal(200, (await s.GetAsync("health", token)).Status);
        // pair --remove는 다른 프로세스에서 파일만 바꾼다
        Assert.Equal(["노트북"], new StateDir(_dir).RemoveDevice("노트북").Select(d => d.Name));
        Assert.Equal(401, (await s.GetAsync("health", token)).Status);
    }

    [Fact]
    public async Task A_device_can_unpair_only_itself()
    {
        await using var s = await TestServer.StartAsync(state: _state);
        var mine = (await s.PairAsync(_state.OpenPairing(), "데스크톱")).Body;
        var other = (await s.PairAsync(_state.OpenPairing(), "노트북")).Body;
        var token = mine.GetProperty("token").GetString()!;
        var otherToken = other.GetProperty("token").GetString()!;

        async Task<int> Unpair(string? t)
        {
            using var req = new HttpRequestMessage(HttpMethod.Delete, "v1/pair");
            if (t is not null) req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", t);
            return (await s.SendAsync(req)).Status;
        }
        Assert.Equal(401, await Unpair(null));
        Assert.Equal(401, await Unpair("wrong"));
        Assert.Equal(400, await Unpair(TestServer.Admin)); // 실행 토큰은 기기가 아니다: 아무것도 지우지 않는다
        Assert.Equal(2, _state.Devices().Count);

        Assert.Equal(200, await Unpair(token));
        Assert.Equal(401, (await s.GetAsync("health", token)).Status);
        Assert.Equal(401, await Unpair(token)); // 한 번 끊으면 그 토큰으로 다시 못 한다
        Assert.Equal(["노트북"], _state.Devices().Select(d => d.Name));
        Assert.Equal(200, (await s.GetAsync("health", otherToken)).Status);
    }

    [Fact]
    public async Task Run_token_and_device_tokens_both_work_in_remote_mode()
    {
        await using var s = await TestServer.StartAsync(state: _state);
        Assert.Equal(200, (await s.GetAsync("health", TestServer.Admin)).Status);
        Assert.Equal(401, (await s.GetAsync("health", "wrong")).Status);
        Assert.Equal(401, (await s.GetAsync("health", null)).Status);

        await using var noAdmin = await TestServer.StartAsync(token: null, state: _state);
        Assert.Equal(401, (await noAdmin.GetAsync("health", null)).Status);
        Assert.Equal(401, (await noAdmin.GetAsync("health", "")).Status);
        var token = (await noAdmin.PairAsync(_state.OpenPairing())).Body.GetProperty("token").GetString();
        Assert.Equal(200, (await noAdmin.GetAsync("health", token)).Status);
    }

    [Fact]
    public async Task Pairing_is_only_open_in_remote_mode_and_takes_small_bodies()
    {
        await using (var local = await TestServer.StartAsync())
            Assert.Equal(401, (await local.PairAsync("123456")).Status);

        await using var s = await TestServer.StartAsync(state: _state);
        _state.OpenPairing();
        using var big = new HttpRequestMessage(HttpMethod.Post, "v1/pair")
        {
            Content = new StringContent(new string('x', 5000), System.Text.Encoding.UTF8, "application/json"),
        };
        Assert.Equal(413, (await s.SendAsync(big)).Status);
    }

    [Fact]
    public void Server_id_is_stable_across_restarts()
    {
        var id = new StateDir(_dir).ServerId();
        Assert.Equal(id, new StateDir(_dir).ServerId());
        Assert.Contains($"\"{id}\"", File.ReadAllText(Path.Combine(_dir, "server.json")));
    }

    /// <summary>깨진 devices.json·server.json을 덮어쓰면 다른 기기의 연결·서버 ID를 모두 잃는다: 쓰지 않고 멈춘다.</summary>
    [Fact]
    public async Task Broken_state_files_are_never_overwritten()
    {
        await using var s = await TestServer.StartAsync(state: _state);
        var token = (await s.PairAsync(_state.OpenPairing())).Body.GetProperty("token").GetString();
        const string broken = "{\"devices\": [ 깨진";
        File.WriteAllText(_state.DevicesFile, broken);

        var r = await s.PairAsync(_state.OpenPairing(), "노트북");
        Assert.Equal(500, r.Status);
        Assert.Equal("state_broken", Type(r));
        Assert.Throws<StateFileException>(() => _state.RemoveDevice("데스크톱"));
        Assert.Equal(401, (await s.GetAsync("health", token)).Status); // 목록을 못 읽으면 기기 토큰은 거부
        Assert.Equal(broken, File.ReadAllText(_state.DevicesFile));

        File.WriteAllText(_state.ServerFile, "[]");
        Assert.Throws<StateFileException>(() => _state.ServerId());
        Assert.Equal("[]", File.ReadAllText(_state.ServerFile));
    }

    [Fact]
    public void State_files_are_private_on_unix()
    {
        if (OperatingSystem.IsWindows()) return;
        _state.OpenPairing();
        _state.AddDevice("노트북");
        foreach (var f in new[] { _state.PairingFile, _state.DevicesFile })
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(f));
    }

    [Fact]
    public void Default_state_dir_per_os()
    {
        Assert.Equal(Path.Combine("/home/u", ".config", "voxt"), StateDir.DefaultPath(false, "/home/u", null));
        Assert.Equal(Path.Combine("/appdata", "voxt", "server"), StateDir.DefaultPath(true, "/home/u", "/appdata"));
        Assert.Equal(Path.Combine("/home/u", "AppData", "Local", "voxt", "server"), StateDir.DefaultPath(true, "/home/u", ""));
    }

    private static string? Type((int Status, System.Text.Json.JsonElement Body) r) =>
        r.Body.GetProperty("error").GetProperty("type").GetString();

    [Fact]
    public async Task Device_list_writes_wait_for_another_process_holding_the_lock()
    {
        // 실행 중인 서버와 pair 명령은 다른 프로세스다. 한쪽이 읽고 고쳐 쓰는 사이에 다른 쪽이 쓰면
        // 끊은 기기가 되살아나거나 방금 페어링한 기기가 사라진다. 다른 StateDir(= 다른 프로세스)가 잠근 동안 쓰지 않아야 한다
        _state.AddDevice("노트북");
        var other = new StateDir(_dir, () => _now);
        Task<IReadOnlyList<Device>>? removing = null;
        other.WithDevicesLock(() =>
        {
            removing = Task.Run(() => _state.RemoveDevice("노트북"));
            Thread.Sleep(400);
            Assert.False(removing.IsCompleted);
            Assert.Equal(["노트북"], other.Devices().Select(d => d.Name));
            return 0;
        });
        Assert.Equal(["노트북"], (await removing!).Select(d => d.Name));
        Assert.Empty(_state.Devices());
    }
}
