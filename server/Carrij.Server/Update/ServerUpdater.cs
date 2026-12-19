using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Carrij.Server.Update;

/// <summary>받기·해시·풀기에 실패했다. 설치 폴더는 그대로다.</summary>
internal sealed class UpdateFailedException(ServerText text, Exception? inner = null) : Exception(text.Korean, inner)
{
    public ServerText Text { get; } = text;
}

internal abstract record UpdateOutcome
{
    /// <summary>폴더를 바꿨다. 서버가 끝나면 launchd가 새 폴더의 서버를 띄운다.</summary>
    public sealed record Updated(string From, string To) : UpdateOutcome;

    /// <summary>최신 릴리스가 지금보다 새것이 아니다. 아무것도 바꾸지 않았다.</summary>
    public sealed record Current(string Latest) : UpdateOutcome;
}

/// <summary>
/// launchd 서비스로 설치한 Mac 서버를 최신 릴리스로 바꾼다 (설계 §6.7 <c>POST /v1/update</c>). 한 줄 설치 스크립트(setup.sh)와 같은 순서:
/// 받기 → 해시 확인 → 설치 폴더 옆(<c>.new</c>)에 풀기 → 새것이면 폴더째 바꾸기(이전 것은 <c>.old</c>).
/// 설정·서버 ID·기기·모델은 설치 폴더 밖에 있어 건드리지 않는다.
/// </summary>
/// <param name="download">릴리스 파일 이름을 받아 그 경로에 쓴다. 받는 곳은 여기서 정해지고 요청으로는 바꿀 수 없다.</param>
/// <param name="versionOf">풀어 둔 폴더의 서버 버전 (<c>carrij-server --version</c>). 모르면 null.</param>
internal sealed class ServerUpdater(string installDir, Func<string, string, CancellationToken, Task> download, Func<string, string?> versionOf)
{
    public const string Asset = "carrij-server-macos-arm64.tar.gz";
    public const string DefaultBase = "https://github.com/LOONACIA/Carrij/releases/latest/download";

    private int _running;

    public string InstallDir { get; } = installDir.TrimEnd('/', '\\');

    /// <summary>
    /// 이 프로세스가 스스로 업데이트할 수 있으면 그 updater, 아니면 null: Mac에서, 설치 묶음 안(run-server.sh 옆)에서,
    /// launchd가 띄운 서비스일 때만 (끝난 뒤 다시 띄워 줄 것이 있어야 한다). 손으로 띄운 서버·Windows는 null.
    /// </summary>
    public static ServerUpdater? ForThisProcess(HttpClient http)
    {
        if (!OperatingSystem.IsMacOS()) return null;
        var dir = AppContext.BaseDirectory;
        if (!File.Exists(Path.Combine(dir, "run-server.sh"))) return null;
        // launchd는 띄운 서비스에 자기 이름을 이 변수로 준다 (터미널에서 띄우면 없거나 "0")
        var job = Environment.GetEnvironmentVariable("XPC_SERVICE_NAME");
        if (string.IsNullOrEmpty(job) || job == "0") return null;
        // 시험용으로만 바꾼다: server.env의 CARRIJ_UPDATE_BASE (Mac 사용자만 쓸 수 있는 파일. 요청으로는 바꿀 수 없다)
        var source = (Environment.GetEnvironmentVariable("CARRIJ_UPDATE_BASE") is { Length: > 0 } b ? b : DefaultBase).TrimEnd('/');
        return new ServerUpdater(dir, async (name, path, ct) =>
        {
            using var response = await http.GetAsync($"{source}/{name}", HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
                throw new UpdateFailedException(new(
                    $"{name}을 받지 못했습니다 (HTTP {(int)response.StatusCode}).",
                    $"Couldn't download {name} (HTTP {(int)response.StatusCode})."));
            await using var file = File.Create(path);
            await response.Content.CopyToAsync(file, ct);
        }, RunVersion);
    }

    /// <summary>한 번에 하나만. false면 이미 업데이트하는 중이다.</summary>
    public bool TryBegin() => Interlocked.Exchange(ref _running, 1) == 0;

    public void End() => Volatile.Write(ref _running, 0);

    public async Task<UpdateOutcome> UpdateAsync(string currentVersion, CancellationToken ct)
    {
        var next = InstallDir + ".new";
        var work = Directory.CreateTempSubdirectory("carrij-update-");
        bool swapped = false;
        try
        {
            var archive = Path.Combine(work.FullName, Asset);
            await download(Asset, archive, ct);
            await download(Asset + ".sha256", archive + ".sha256", ct);
            var expected = File.ReadAllText(archive + ".sha256").Split((char[])[' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            string actual;
            await using (var f = File.OpenRead(archive)) actual = Convert.ToHexString(await SHA256.HashDataAsync(f, ct));
            if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                throw new UpdateFailedException(new(
                    "받은 파일의 해시가 맞지 않습니다.",
                    "The downloaded file doesn't match its checksum."));

            // 돌고 있는 서버가 쓰는 파일을 덮어쓰지 않도록 옆 폴더에 푼다. 묶음 밖을 가리키는 항목은 TarFile이 거부한다
            if (Directory.Exists(next)) Directory.Delete(next, true);
            Directory.CreateDirectory(next);
            await using (var f = File.OpenRead(archive))
            await using (var gz = new GZipStream(f, CompressionMode.Decompress))
                await TarFile.ExtractToDirectoryAsync(gz, next, overwriteFiles: false, ct);
            if (!File.Exists(Path.Combine(next, "carrij-server")) || !File.Exists(Path.Combine(next, "run-server.sh")))
                throw new UpdateFailedException(new(
                    "받은 묶음에 서버 실행 파일이 없습니다.",
                    "The downloaded package is missing the server executable."));
            MakeExecutable(next);

            var latest = versionOf(next) ?? throw new UpdateFailedException(new(
                "받은 서버의 버전을 알 수 없습니다.",
                "Couldn't determine the downloaded server version."));
            if (!IsNewer(latest, currentVersion))
            {
                Directory.Delete(next, true);
                return new UpdateOutcome.Current(latest);
            }

            var old = InstallDir + ".old";
            if (Directory.Exists(old)) Directory.Delete(old, true);
            Directory.Move(InstallDir, old);
            try
            {
                Directory.Move(next, InstallDir);
            }
            catch
            {
                Directory.Move(old, InstallDir); // 설치 폴더가 비지 않게 되돌린다
                throw;
            }
            swapped = true;
            return new UpdateOutcome.Updated(currentVersion, latest);
        }
        catch (Exception e) when (e is not (UpdateFailedException or OperationCanceledException))
        {
            throw new UpdateFailedException(new(
                $"업데이트하지 못했습니다: {e.Message}",
                $"Update failed: {e.Message}"), e);
        }
        finally
        {
            try
            {
                work.Delete(true);
                if (!swapped && Directory.Exists(next)) Directory.Delete(next, true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>latest가 current보다 새 버전인지. 빌드 정보(+커밋)와 시험판 꼬리표(-rc)는 보지 않는다.</summary>
    internal static bool IsNewer(string latest, string current) =>
        Core(latest) is { } l && (Core(current) is not { } c || l > c);

    private static Version? Core(string version)
    {
        var core = version.Trim().Split('+', '-')[0];
        return Version.TryParse(core, out var v) ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : null;
    }

    private static void MakeExecutable(string dir)
    {
        if (OperatingSystem.IsWindows()) return;
        const UnixFileMode exec = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
        foreach (var file in Directory.EnumerateFiles(dir, "*.sh").Append(Path.Combine(dir, "carrij-server")).Append(Path.Combine(dir, "createdump")))
            if (File.Exists(file)) File.SetUnixFileMode(file, exec);
    }

    private static string? RunVersion(string dir)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Path.Combine(dir, "carrij-server"), "--version")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
            });
            if (p is null) return null;
            var output = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(30_000))
            {
                p.Kill();
                return null;
            }
            return p.ExitCode == 0 && output.Trim() is { Length: > 0 } v ? v : null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
        {
            return null;
        }
    }
}
