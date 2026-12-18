using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Voxt.Server.Pairing;

/// <summary>
/// 원격 서버의 상태 폴더: 서버 ID, 페어링한 기기, 대기 중인 페어링 코드 (설계 §6.7).
/// 파일로만 주고받는다. <c>pair</c> 명령(서버 컴퓨터의 터미널)이 코드를 쓰고, 실행 중인 서버가
/// <c>POST /v1/pair</c>로 받은 코드를 확인해 기기 토큰을 발급한다. 상태 폴더에 쓸 수 있는 사람만 페어링을 열 수 있다.
/// <list type="bullet">
/// <item><c>server.json</c> {"id": 서버 ID}</item>
/// <item><c>devices.json</c> {"devices": [{id, name, token_hash, paired_at, last_seen}]} 토큰은 SHA-256 해시만</item>
/// <item><c>pairing.json</c> {code_hash, expires, attempts} → 쓰이면 {used_by, used_at}</item>
/// </list>
/// 형식은 예전 Python 서버와 같다 (이미 페어링한 기기가 그대로 붙도록). 시각은 유닉스 초(실수).
/// </summary>
internal sealed class StateDir
{
    public const int CodeDigits = 6;
    public static readonly TimeSpan CodeTtl = TimeSpan.FromMinutes(5);
    /// <summary>앱이 만든 비밀값(<c>pair --accept</c>)은 설치가 끝날 때까지 기다리므로 더 오래 연다.</summary>
    public static readonly TimeSpan InviteTtl = TimeSpan.FromMinutes(30);
    /// <summary>비밀값의 최소 길이: 6자리 코드는 5분·5번으로 막지만, 30분 열어 두는 값은 맞히기 어려워야 한다.</summary>
    public const int MinInviteLength = 16;
    public const int MaxAttempts = 5;
    public const int MaxDeviceName = 64;
    /// <summary>last_seen은 이 간격보다 자주 파일에 쓰지 않는다.</summary>
    private const double LastSeenIntervalS = 60 * 60;

    private readonly Func<double> _clock;
    private readonly Lock _lock = new();
    private long? _devicesStamp = -1;
    private Dictionary<string, string> _hashes = new(); // token_hash → device id
    private readonly Dictionary<string, double> _seenWritten = new();

    public StateDir(string path, Func<double>? clock = null)
    {
        Path = path;
        _clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0);
    }

    public string Path { get; }
    public string ServerFile => System.IO.Path.Combine(Path, "server.json");
    public string DevicesFile => System.IO.Path.Combine(Path, "devices.json");
    public string PairingFile => System.IO.Path.Combine(Path, "pairing.json");

    /// <summary>Mac·Linux는 <c>~/.config/voxt</c>, Windows는 <c>%LOCALAPPDATA%\voxt\server</c>.</summary>
    public static string DefaultPath(bool windows, string home, string? localAppData) =>
        windows
            ? System.IO.Path.Combine(string.IsNullOrEmpty(localAppData) ? System.IO.Path.Combine(home, "AppData", "Local") : localAppData, "voxt", "server")
            : System.IO.Path.Combine(home, ".config", "voxt");

    public static string DefaultPath() => DefaultPath(OperatingSystem.IsWindows(),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable("LOCALAPPDATA"));

    // ---- 서버 ID ----

    public string ServerId()
    {
        var data = ReadJson(ServerFile) ?? new JsonObject();
        if (data["id"] is JsonValue v && v.TryGetValue<string>(out var id) && id.Length > 0) return id;
        id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));
        data["id"] = id;
        WriteJson(ServerFile, data);
        return id;
    }

    // ---- 기기 ----

    private List<JsonObject> LoadDevices()
    {
        var data = ReadJson(DevicesFile);
        return data?["devices"] is JsonArray list ? list.OfType<JsonObject>().ToList() : [];
    }

    public IReadOnlyList<Device> Devices() => LoadDevices().Select(ToDevice).ToList();

    private static Device ToDevice(JsonObject d) =>
        new(Str(d, "id"), Str(d, "name"), Num(d, "paired_at") ?? 0, Num(d, "last_seen"));

    /// <summary>devices.json이 바뀌었으면 다시 읽는다 (<c>pair --remove</c>가 재시작 없이 반영되게).</summary>
    private void Refresh()
    {
        long? stamp = File.Exists(DevicesFile) ? File.GetLastWriteTimeUtc(DevicesFile).Ticks ^ new FileInfo(DevicesFile).Length : null;
        if (stamp == _devicesStamp) return;
        _devicesStamp = stamp;
        List<JsonObject> devices;
        try
        {
            devices = LoadDevices();
        }
        catch (StateFileException e)
        {
            Log.Error($"기기 토큰을 받지 않습니다: {e.Message}"); // 고쳐서 파일이 바뀌면 다시 읽는다
            devices = [];
        }
        _hashes = devices.Where(d => d["token_hash"] is JsonValue)
            .GroupBy(d => Str(d, "token_hash")).ToDictionary(g => g.Key, g => Str(g.Last(), "id"));
    }

    /// <summary>기기 토큰이면 기기 ID를 돌려준다.</summary>
    public string? Verify(string token)
    {
        if (string.IsNullOrEmpty(token)) return null;
        var digest = Encoding.ASCII.GetBytes(Hash(token));
        lock (_lock)
        {
            Refresh();
            string? deviceId = null;
            foreach (var (known, id) in _hashes)
                if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(known), digest))
                    deviceId = id;
            if (deviceId is not null) Touch(deviceId);
            return deviceId;
        }
    }

    private void Touch(string deviceId)
    {
        var now = _clock();
        if (now - _seenWritten.GetValueOrDefault(deviceId) < LastSeenIntervalS) return;
        _seenWritten[deviceId] = now;
        try
        {
            // 잠근 뒤 다시 읽어, 그사이 pair --remove로 지운 기기를 되살리지 않는다
            WithDevicesLock(() =>
            {
                var devices = LoadDevices();
                var mine = devices.Where(d => Str(d, "id") == deviceId).ToList();
                if (mine.Count == 0) return 0;
                foreach (var d in mine) d["last_seen"] = now;
                WriteDevices(devices);
                return 0;
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or StateFileException)
        {
            // last_seen은 참고용이라 실패해도 인증에는 영향 없음
        }
    }

    /// <summary>새 토큰을 만든다. <paramref name="replaceId"/>가 목록에 있으면 그 항목을 같은 ID로 바꾸고(이전 토큰은 끊김), 없으면 더한다.</summary>
    public (string Token, Device Device) AddDevice(string name, string? replaceId = null)
    {
        var token = Base64Url(RandomNumberGenerator.GetBytes(32));
        var now = _clock();
        var device = WithDevicesLock(() =>
        {
            var devices = LoadDevices();
            var old = string.IsNullOrEmpty(replaceId) ? null : devices.FirstOrDefault(d => Str(d, "id") == replaceId);
            var added = new JsonObject
            {
                ["id"] = old is not null ? Str(old, "id") : Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6)),
                ["name"] = name,
                ["token_hash"] = Hash(token),
                ["paired_at"] = now,
                ["last_seen"] = now,
            };
            if (old is not null) devices[devices.IndexOf(old)] = added;
            else devices.Add(added);
            WriteDevices(devices);
            return added;
        });
        _devicesStamp = -1; // 같은 시각 단위 안에 다시 써도 이전 토큰이 남지 않게 다음 확인에서 다시 읽는다
        _seenWritten[Str(device, "id")] = now;
        return (token, ToDevice(device));
    }

    /// <summary>기기 ID로만 지운다 (앱의 "연결 끊기": 이름이 같은 다른 기기를 지우지 않게).</summary>
    public bool RemoveDeviceById(string id) => WithDevicesLock(() =>
    {
        var devices = LoadDevices();
        var removed = devices.Where(d => Str(d, "id") == id).ToList();
        if (removed.Count > 0) WriteDevices(devices.Except(removed).ToList());
        _devicesStamp = -1; // 같은 시각 단위 안에 지워도 지운 토큰이 남지 않게 다음 확인에서 다시 읽는다
        return removed.Count > 0;
    });

    public IReadOnlyList<Device> RemoveDevice(string nameOrId) => WithDevicesLock(() =>
    {
        var devices = LoadDevices();
        var removed = devices.Where(d => Str(d, "name") == nameOrId || Str(d, "id") == nameOrId).ToList();
        if (removed.Count > 0) WriteDevices(devices.Except(removed).ToList());
        return (IReadOnlyList<Device>)removed.Select(ToDevice).ToList();
    });

    /// <summary>
    /// devices.json을 읽고 고쳐 쓰는 동안 다른 프로세스(실행 중인 서버와 <c>pair</c> 명령)가 끼어들지 못하게 잠근다.
    /// 끼어들면 한쪽이 옛 목록을 다시 써서, 끊은 기기의 토큰이 되살아나거나 방금 페어링한 기기가 사라진다.
    /// 잠금 파일을 FileShare.None으로 연다 (Windows는 공유 위반, Mac·Linux는 .NET이 flock으로 잠근다).
    /// </summary>
    internal T WithDevicesLock<T>(Func<T> action)
    {
        Directory.CreateDirectory(Path);
        var options = new FileStreamOptions { Mode = FileMode.OpenOrCreate, Access = FileAccess.ReadWrite, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        var lockPath = System.IO.Path.Combine(Path, ".devices.lock");
        var deadline = Environment.TickCount64 + 5000;
        while (true)
        {
            FileStream held;
            try
            {
                held = new FileStream(lockPath, options);
            }
            catch (IOException) when (Environment.TickCount64 < deadline)
            {
                Thread.Sleep(20);
                continue;
            }
            using (held) return action();
        }
    }

    private void WriteDevices(List<JsonObject> devices) =>
        WriteJson(DevicesFile, new JsonObject { ["devices"] = new JsonArray(devices.Select(d => (JsonNode)d.DeepClone()).ToArray()) });

    // ---- 고른 모델 (원격 서버) ----

    /// <summary>앱이 고른 모델 (<c>POST /v1/model</c>, <c>set-model</c>). 다시 시작해도 이것을 쓴다 (--model보다 앞). 없으면 null.</summary>
    public string? SavedModel()
    {
        var data = ReadJson(ServerFile);
        return data?["model"] is JsonValue v && v.TryGetValue<string>(out var m) && m.Length > 0 ? m : null;
    }

    /// <summary>server.json의 다른 값(서버 ID)은 그대로 두고 모델만 쓴다.</summary>
    public void SaveModel(string model)
    {
        lock (_lock)
        {
            var data = ReadJson(ServerFile) ?? new JsonObject();
            data["model"] = model;
            WriteJson(ServerFile, data);
        }
    }

    // ---- 페어링 코드 ----

    public string OpenPairing()
    {
        var code = string.Concat(Enumerable.Range(0, CodeDigits).Select(_ => (char)('0' + RandomNumberGenerator.GetInt32(10))));
        Open(code, CodeTtl);
        return code;
    }

    /// <summary>
    /// 앱이 만들어 설치 명령에 넣은 비밀값으로 페어링을 연다 (<c>pair --accept</c>, 설계 §6.7). 6자리 코드와 같은 자리에 두므로
    /// 한 번만 쓰이고 틀린 횟수도 같이 센다. 영문·숫자 <see cref="MinInviteLength"/>자 이상만 받는다.
    /// </summary>
    public void AcceptInvite(string secret)
    {
        if (!IsInviteSecret(secret))
            throw new ArgumentException($"비밀값은 영문과 숫자 {MinInviteLength}자 이상이어야 합니다.", nameof(secret));
        Open(secret, InviteTtl);
    }

    public static bool IsInviteSecret(string? secret) =>
        secret is { Length: >= MinInviteLength and <= 128 } && secret.All(char.IsAsciiLetterOrDigit);

    private void Open(string code, TimeSpan ttl) => WriteJson(PairingFile, new JsonObject
    {
        ["code_hash"] = Hash(code),
        ["expires"] = _clock() + ttl.TotalSeconds,
        ["attempts"] = 0,
    });

    /// <summary>pairing.json. 없거나 깨졌으면 null (잃어도 되는 파일이라 닫힌 것으로 본다).</summary>
    public JsonObject? PairingState() => ReadJson(PairingFile, brokenOk: true);

    public void ClosePairing()
    {
        try
        {
            File.Delete(PairingFile);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }

    /// <summary>코드가 맞으면 기기 토큰을 준다. <paramref name="previousId"/>: 이 기기가 전에 받은 기기 ID (다시 페어링하면 그 항목을 바꾼다).</summary>
    public (string Token, Device Device) Pair(string? code, string? deviceName, string? previousId = null, string? acceptLanguage = null)
    {
        var name = string.Join(' ', (deviceName ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (name.Length > MaxDeviceName) name = name[..MaxDeviceName];
        if (name.Length == 0) name = new ServerText("이름 없는 기기", "Unnamed device").ForRequest(acceptLanguage);
        code = string.Concat((code ?? "").Where(c => !char.IsWhiteSpace(c)));
        lock (_lock)
        {
            var state = ReadJson(PairingFile, brokenOk: true);
            if (state is null || state["code_hash"] is not JsonValue)
                throw new PairingException(403, "pairing_closed", new(
                    "페어링이 열려 있지 않습니다. 서버 컴퓨터에서 pair 명령으로 코드를 받으세요.",
                    "Pairing is closed. Run pair on the server to get a code."));
            if (_clock() > (Num(state, "expires") ?? 0))
            {
                ClosePairing();
                throw new PairingException(403, "pairing_expired", new(
                    "코드가 만료됐습니다. pair 명령을 다시 실행하세요.",
                    "Code expired. Run pair again."));
            }
            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(code)), Encoding.ASCII.GetBytes(Str(state, "code_hash"))))
            {
                var attempts = (int)(Num(state, "attempts") ?? 0) + 1;
                if (attempts >= MaxAttempts)
                {
                    ClosePairing();
                    throw new PairingException(403, "pairing_locked", new(
                        "코드가 여러 번 틀려 폐기했습니다. pair 명령을 다시 실행하세요.",
                        "Too many incorrect attempts. Run pair again for a new code."));
                }
                state["attempts"] = attempts;
                WriteJson(PairingFile, state);
                throw new PairingException(403, "pairing_wrong_code", new(
                    $"코드가 틀렸습니다 ({MaxAttempts - attempts}번 남음).",
                    $"Incorrect pairing code. Attempts left: {MaxAttempts - attempts}."));
            }
            (string Token, Device Device) result;
            try
            {
                result = AddDevice(name, (previousId ?? "").Trim() is { Length: > 0 } p ? p : null);
            }
            catch (StateFileException e)
            {
                Log.Error($"페어링 실패: {e.Message}");
                throw new PairingException(500, "state_broken", new(
                    "서버의 기기 목록 파일이 깨져 있습니다. 서버 로그를 확인하세요.",
                    "The paired device list is damaged. Check the server logs."));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Error($"페어링 실패: 기기 목록을 쓸 수 없습니다: {e.Message}");
                throw new PairingException(500, "state_broken", new(
                    "서버가 기기 목록 파일에 쓰지 못했습니다. 서버 로그를 확인하세요.",
                    "Couldn't save the paired device list. Check the server logs."));
            }
            try
            {
                WriteJson(PairingFile, new JsonObject { ["used_by"] = result.Device.Name, ["used_at"] = _clock() });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // 기기는 이미 더했으니 토큰을 돌려준다. 코드를 닫지 못하면 지워서라도 다시 쓰이지 않게 한다
                Log.Warn($"페어링 코드를 닫는 기록을 쓰지 못했습니다: {e.Message}");
                try { ClosePairing(); } catch (Exception ce) when (ce is IOException or UnauthorizedAccessException) { }
            }
            return result;
        }
    }

    // ---- 파일 ----

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string Str(JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";

    private static double? Num(JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue<double>(out var d) ? d : null;

    /// <summary>없으면 null. 깨졌으면 <see cref="StateFileException"/> (<paramref name="brokenOk"/>면 null: 잃어도 되는 pairing.json용).</summary>
    private static JsonObject? ReadJson(string path, bool brokenOk = false)
    {
        string text;
        try
        {
            text = File.ReadAllText(path, Encoding.UTF8);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (IOException e)
        {
            if (brokenOk) return null;
            throw new StateFileException(new(
                $"{path}을(를) 읽을 수 없습니다 ({e.Message}). 고치거나 지운 뒤 다시 시도하세요.",
                $"Couldn't read {path} ({e.Message}). Fix or delete the file and try again."));
        }
        try
        {
            if (JsonNode.Parse(text) is JsonObject o) return o;
        }
        catch (JsonException)
        {
        }
        if (brokenOk) return null;
        throw new StateFileException(new(
            $"{path}의 형식이 잘못됐습니다. 고치거나 지운 뒤 다시 시도하세요.",
            $"Invalid format in {path}. Fix or delete the file and try again."));
    }

    /// <summary>임시 파일에 쓰고 바꿔치기해서, 읽는 쪽이 반쯤 쓴 파일을 보지 않게 한다. Mac·Linux에서 권한 600.</summary>
    private static void WriteJson(string path, JsonObject data)
    {
        var dir = System.IO.Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);
        var tmp = System.IO.Path.Combine(dir, $".{System.IO.Path.GetFileName(path)}.{Environment.ProcessId}.tmp");
        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using (var fs = new FileStream(tmp, options))
        {
            using (var w = new Utf8JsonWriter(fs, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
                data.WriteTo(w);
            fs.Flush(flushToDisk: true); // 바꿔치기한 뒤 전원이 나가도 빈 파일이 남지 않게
        }
        File.Move(tmp, path, overwrite: true);
    }
}

internal sealed record Device(string Id, string Name, double PairedAt, double? LastSeen);

/// <summary>상태 파일이 있는데 읽을 수 없다. 덮어쓰면 기기 목록·서버 ID를 잃으므로 쓰지 않고 멈춘다.</summary>
internal sealed class StateFileException(ServerText text) : Exception(text.Korean)
{
    public ServerText Text { get; } = text;
}

internal sealed class PairingException(int status, string type, ServerText text) : Exception(text.Korean)
{
    public ServerText Text { get; } = text;
    public int Status { get; } = status;
    public string Type { get; } = type;
}
