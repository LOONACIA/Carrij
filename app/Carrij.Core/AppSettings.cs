using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Carrij;

/// <summary>기기별 설정. %LOCALAPPDATA%\carrij\settings.json (없으면 기본값으로 만든다).</summary>
public sealed class AppSettings
{
    /// <summary>단축키 조합. 키 이름은 Ctrl, Win, Alt, Shift (좌우 구분: LCtrl, RWin 등), F1~F24, 0x가상키코드.</summary>
    public List<string> Hotkey { get; set; } = ["Ctrl", "Win"];

    /// <summary>이보다 짧게 눌렀다 떼면 탭(토글) 모드, 길면 홀드 모드.</summary>
    public int HoldThresholdMs { get; set; } = 300;

    public double MinRecordingSeconds { get; set; } = 0.5;
    public double MaxRecordingSeconds { get; set; } = 300;

    /// <summary>이보다 짧은 녹음은 언어 자동 감지 대신 ShortClipLanguage로 지정한다 (모델 카드 권장).</summary>
    public double ShortClipSeconds { get; set; } = 4;
    public string ShortClipLanguage { get; set; } = "ko";
    public string UiLanguage { get; set; } = "system";
    public string Language { get; set; } = "auto";

    /// <summary>clean 또는 verbatim.</summary>
    public string TranscriptMode { get; set; } = "clean";

    /// <summary>녹음 장치. id가 비어 있으면 Windows 기본 입력 장치.</summary>
    public MicrophoneSettings Microphone { get; set; } = new();

    public ServerSettings Server { get; set; } = new();
    public PasteSettings Paste { get; set; } = new();

    /// <summary>녹음 길이에 맞는 언어. 자동 감지일 때만 짧은 녹음에 ShortClipLanguage를 쓴다 (짧으면 감지가 틀리기 쉬움).</summary>
    public string LanguageFor(double durationSeconds) =>
        string.Equals(Language, "auto", StringComparison.OrdinalIgnoreCase) && durationSeconds < ShortClipSeconds
            ? ShortClipLanguage
            : Language;
}

public sealed class MicrophoneSettings
{
    /// <summary>Windows 장치 ID. null이면 기본 장치.</summary>
    public string? Id { get; set; }

    /// <summary>장치 이름. ID로 못 찾을 때(USB 포트를 바꾼 경우 등) 이름으로 다시 찾는다.</summary>
    public string? Name { get; set; }
}

public sealed class RememberedServer
{
    public string? Url { get; set; }
    public string? Token { get; set; }
    public string? Id { get; set; }
    public string? Name { get; set; }
}

public sealed class ServerSettings
{
    /// <summary>외부 서버 주소. 지정하면 서버를 직접 실행하지 않는다 (예: http://127.0.0.1:8765).</summary>
    public string? Url { get; set; }

    /// <summary>외부 서버의 토큰. 페어링으로 받은 이 기기 전용 토큰.</summary>
    public string? Token { get; set; }

    /// <summary>페어링한 원격 서버의 ID. 주소가 바뀌면 mDNS로 이 ID를 찾아 다시 붙는다.</summary>
    public string? Id { get; set; }

    /// <summary>페어링한 원격 서버의 이름 (표시용).</summary>
    public string? Name { get; set; }

    /// <summary>
    /// 마지막 페어링에서 서버가 준 이 기기의 ID. 다시 페어링할 때 보내 서버 기기 목록에 이전 항목이 쌓이지 않게 한다 (설계 §6.7).
    /// "이 PC"로 바꿔도 지우지 않는다 (나중에 같은 서버에 다시 붙을 때 쓰도록).
    /// </summary>
    public string? DeviceId { get; set; }

    /// <summary>
    /// 원격 서버(<see cref="Url"/>)를 쓰지 않을 때 이 PC에서 서버를 띄울지. false면 아무 서버도 띄우지 않고 고르기를 기다린다.
    /// 처음 실행에 이 PC에 모델이 없으면 false로 두고 받을지 묻는다 (설계 §7.2).
    /// </summary>
    public bool RunLocal { get; set; }

    /// <summary>
    /// "이 PC"로 바꾸기 전에 쓰던 원격 서버 (주소·토큰). 원격으로 다시 바꾸거나 "그만 받기"를 하면 코드 없이 이것으로 다시 붙는다
    /// (설계 §6.7). 원격 서버에 연결하면 비운다.
    /// </summary>
    public RememberedServer? Remembered { get; set; }

    /// <summary>
    /// 이 PC에서 띄우는 서버를 같은 네트워크의 다른 PC에도 나눠 줄지 (설계 §6.7 "Windows PC가 서버를 공유").
    /// 켜면 서버를 원격 서버(8765 포트, mDNS 알림, 페어링)로 띄운다. 원격 서버를 쓰는 동안은 뜻이 없다.
    /// </summary>
    public bool Share { get; set; }

    /// <summary>서버 실행 파일(carrij-server.exe)이 있는 폴더. 비우면 carrij.exe 옆 server 폴더.</summary>
    public string? Directory { get; set; }

    /// <summary>2.0, nano 또는 ONNX 변환본 폴더 (fake: 확인용 가짜 모델).</summary>
    public string Model { get; set; } = "2.0";

    /// <summary>로컬 서버가 인코더를 돌릴 곳: auto, webgpu, cpu.</summary>
    public string Device { get; set; } = "auto";

    public int? Threads { get; set; }

    /// <summary>변환 시간 제한 = 기본 + 녹음 길이(초) × 초당 추가.</summary>
    public double TimeoutBaseSeconds { get; set; } = 20;
    public double TimeoutPerAudioSecond { get; set; } = 0.5;

    /// <summary>서버가 예기치 않게 종료됐을 때 5분 안에 자동으로 다시 시작하는 최대 횟수.</summary>
    public int MaxAutoRestarts { get; set; } = 3;
}

public sealed class PasteSettings
{
    /// <summary>false면 붙여넣지 않고 클립보드에만 넣는다.</summary>
    public bool AutoPaste { get; set; } = true;

    public bool RestoreClipboard { get; set; } = true;

    /// <summary>Ctrl+V를 보낸 뒤 원래 클립보드를 되돌리기까지 기다리는 시간.</summary>
    public int RestoreDelayMs { get; set; } = 500;

    /// <summary>붙여넣기 전에 Ctrl·Win 등이 떼어지기를 기다리는 최대 시간.</summary>
    public int ModifierReleaseTimeoutMs { get; set; } = 1500;
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    /// <summary>설정을 읽는다. 파일이 없으면 기본값으로 만들고, 형식이 틀리면 기본값을 쓰되 파일은 건드리지 않는다.</summary>
    public static AppSettings Load(string path, out string? error)
    {
        var settings = LoadDeferred(path, out var describe);
        error = describe?.Invoke(UiText.Current);
        return settings;
    }

    internal static AppSettings LoadDeferred(string path, out Func<UiText, string>? error)
    {
        error = null;
        if (!File.Exists(path))
        {
            var created = CreateDefaults();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, JsonSerializer.Serialize(created, Options));
            }
            catch (Exception ex)
            {
                error = text => text.SettingsCreateFailed(ex.Message);
            }
            return created;
        }
        try
        {
            var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options) ?? CreateDefaults();
            loaded.Server ??= new ServerSettings();
            loaded.Paste ??= new PasteSettings();
            loaded.Microphone ??= new MicrophoneSettings();
            loaded.Hotkey ??= ["Ctrl", "Win"];
            if (loaded.UiLanguage is not ("ko" or "en")) loaded.UiLanguage = "system";
            return loaded;
        }
        catch (Exception ex)
        {
            error = text => text.SettingsInvalid(ex.Message);
            return CreateDefaults();
        }
    }

    /// <summary>값 하나를 설정 파일에 저장한다 (트레이 메뉴). 다른 값과 주석은 그대로 둔다.</summary>
    public static bool TrySaveValue(string path, IReadOnlyList<string> keyPath, JsonNode? value, out string? error)
    {
        error = null;
        try
        {
            string json = File.Exists(path) ? File.ReadAllText(path) : "{}";
            string updated = JsonValuePatcher.SetValue(json, keyPath, value);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + ".tmp";
            File.WriteAllText(temp, updated);
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (JsonException ex)
        {
            error = UiText.Current.SettingsFormat(ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = UiText.Current.SettingsWriteFailed(ex.Message);
        }
        return false;
    }

    public static AppSettings CreateDefaults()
    {
        var settings = new AppSettings();
        settings.Server.Model = RecommendedLocalModel();
        return settings;
    }

    /// <summary>
    /// 이 PC에 추천하는 모델. 서버의 device=auto가 GPU를 쓸 PC(Mac, Vulkan 로더가 있는 x64 Windows. 설계 §4.1)면 2.0,
    /// 아니면 CPU 코어 수로 가른다: 8개 이상이면 2.0, 아니면 가벼운 nano. 처음 받기 전에 묻는 창에 "추천"으로 보일 뿐, 사용자가 고른다.
    /// </summary>
    public static string RecommendedLocalModel() => LikelyGpu() || Environment.ProcessorCount >= 8 ? "2.0" : "nano";

    private static bool LikelyGpu() =>
        OperatingSystem.IsMacOS()
        || (OperatingSystem.IsWindows() && System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.X64
            && File.Exists(Path.Combine(Environment.SystemDirectory, "vulkan-1.dll")));
}
