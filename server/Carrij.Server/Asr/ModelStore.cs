using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Carrij.Server.Asr;

/// <summary>받을 파일 하나. <see cref="Sha256"/>이 없으면 git blob SHA-1(<see cref="GitSha1"/>)로 확인한다.</summary>
internal sealed record ModelFile(string Path, long Size, string? Sha256 = null, string? GitSha1 = null);

/// <summary>모델 하나의 ONNX 변환본 (Hugging Face 저장소의 고정 리비전).</summary>
internal sealed record ModelSpec(string Alias, string Name, string Repo, string Revision, IReadOnlyList<ModelFile> Files)
{
    public IEnumerable<ModelFile> FilesFor(string variant) =>
        Files.Where(f => !f.Path.StartsWith("onnx/", StringComparison.Ordinal) || f.Path.Contains($"_{variant}.onnx", StringComparison.Ordinal));
}

/// <summary>
/// 모델 파일을 Hugging Face에서 받아 둔다 (설계 §7.1). 리비전을 고정하고 크기·해시를 확인한 파일만 쓴다.
/// 받는 중에는 <c>.part</c>로 두고, 끊기면 이어서 받는다. 위치는 <see cref="DefaultRoot"/> 아래 <c>저장소/리비전/</c>.
/// </summary>
internal sealed class ModelStore(string root)
{
    private const string Tokenizer = "16371a71ddd4380f565fff11ee3faed9a746fc43"; // 2.0·nano 같은 tokenizer.json

    public static readonly IReadOnlyList<ModelSpec> Catalog =
    [
        new("2.0", "CohereLabs/cohere-transcribe-2.0", "onnx-community/cohere-transcribe-2.0-ONNX", "03597dd031704c6ca168d70cfe7026176dd952b5",
        [
            new("tokenizer.json", 1816684, GitSha1: Tokenizer),
            new("onnx/encoder_model_q4.onnx", 2067265, "34dbbc4dff74a1cf1e419f65494bad993953e125fa385cf9f32cf12a008773bf"),
            new("onnx/encoder_model_q4.onnx_data", 1073694164, "6e94aa110c11a693595ddbd338454807fb67af1b7c7d4f3113008b278bd3422f"),
            new("onnx/encoder_model_q4.onnx_data_1", 1047756800, "8b083a54bbb5f4acdb043a2465b09b1c3a9fa11807f6bf5d629ba82eeb06f5e7"),
            new("onnx/encoder_model_q4f16.onnx", 3301187, "2a0e972336883731f0caab78be198de2b63b7ddb54dba9b17bf23024ddd4e418"),
            new("onnx/encoder_model_q4f16.onnx_data", 1073306346, "437bacdd3352dca85ccd84d16e767fda236d92aa23f9688eae7cad3f2ee9c28b"),
            new("onnx/encoder_model_q4f16.onnx_data_1", 421171200, "a00ed04a556a708989e4c345e0f7288605c4e0a33db6516b3b0f63540bab7dca"),
            new("onnx/decoder_model_merged_q4.onnx", 455346, "3feaf38843453f8d214ebfa74fe71fae1f2e34bdbc1a42a4568f53ff6599fb7d"),
            new("onnx/decoder_model_merged_q4.onnx_data", 161583104, "02df5f34e56c9df9731cb07df306f28893d20eeb0f6a605296be9084b0792e3c"),
        ]),
        new("nano", "CohereLabs/cohere-transcribe-2.0-nano", "onnx-community/cohere-transcribe-2.0-nano-ONNX", "772ddbc4c50b683b944afd58dc48e1bbc9040797",
        [
            new("tokenizer.json", 1816684, GitSha1: Tokenizer),
            new("onnx/encoder_model_q4.onnx", 963817, "785079b9d128be0c60875457f9d532d54a3877f9872a508618951c5806341030"),
            new("onnx/encoder_model_q4.onnx_data", 423022036, "455bd3e0856f847048a851f46bdbd1ae1b4e270ba2b1f0e9268bfc94a5e4cfaa"),
            new("onnx/encoder_model_q4f16.onnx", 1393159, "2ba39f89770b172014a910b8e4f13fc628ed9f054121652abb12ef208b48c798"),
            new("onnx/encoder_model_q4f16.onnx_data", 290239210, "1b842e5a9edefae5767f213df14843905eb82339597979017364449dfe1120a9"),
            new("onnx/decoder_model_merged_q4.onnx", 231730, "4cfefda868de8c21a6dc61f1b02866fa9a6a2a6adc665f3fa2ed7d7d4aae2a87"),
            new("onnx/decoder_model_merged_q4.onnx_data", 119590912, "f16753ba8f7be5743b85430768d2f956aee6cf88bd16ca858e2234488a385a67"),
        ]),
    ];

    public static ModelSpec? Find(string alias) =>
        Catalog.FirstOrDefault(m => string.Equals(m.Alias, alias, StringComparison.OrdinalIgnoreCase)
                                    || string.Equals(m.Name, alias, StringComparison.OrdinalIgnoreCase));

    /// <summary>Windows <c>%LOCALAPPDATA%\carrij\models</c>, 그 밖 <c>~/.cache/carrij/models</c> (XDG_CACHE_HOME이 있으면 그 아래).</summary>
    public static string DefaultRoot()
    {
        if (OperatingSystem.IsWindows())
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "carrij", "models");
        var cache = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
        if (string.IsNullOrEmpty(cache)) cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache");
        return Path.Combine(cache, "carrij", "models");
    }

    public string Root { get; } = root;

    /// <summary>받는 중이면 (받은 바이트, 전체 바이트). 아니면 null.</summary>
    public (long Done, long Total)? Progress { get; private set; }

    public string DirectoryFor(ModelSpec spec) => Path.Combine(RepoDirectory(spec), spec.Revision);

    /// <summary>모델 하나의 폴더 (리비전 폴더들과 받다 만 .part까지). 지울 때 이것을 통째로.</summary>
    private string RepoDirectory(ModelSpec spec) => Path.Combine(Root, spec.Repo.Replace('/', '_'));

    /// <summary>받아 둔(받다 만 것 포함) 모델과 디스크에서 차지하는 바이트 (설계 §6.7 받은 모델 지우기).</summary>
    public IReadOnlyList<(ModelSpec Spec, long Bytes)> Installed() =>
    [
        .. Catalog.Select(spec => (spec, dir: new DirectoryInfo(RepoDirectory(spec))))
            .Where(x => x.dir.Exists)
            .Select(x => (x.spec, x.dir.EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length)))
            .Where(x => x.Item2 > 0),
    ];

    /// <summary>모델 폴더를 지운다. 쓰는 중인 모델은 부르는 쪽이 막는다. 없었으면 false.</summary>
    public bool Delete(ModelSpec spec)
    {
        var dir = RepoDirectory(spec);
        if (!Directory.Exists(dir)) return false;
        Directory.Delete(dir, recursive: true);
        Log.Info($"받은 모델을 지웠습니다: {spec.Alias} ({dir})");
        return true;
    }

    /// <summary>
    /// 인코더 <paramref name="keepVariant"/>로 잘 돈 뒤, 받아 둔 다른 인코더를 지운다 (받다 만 <c>.part</c>, accuracy_level 사본 <c>.a4.onnx</c> 포함).
    /// GPU를 쓰게 된 PC에 CPU용 인코더(2.0은 약 2.1GB)가 남지 않게. 디코더와 tokenizer는 건드리지 않는다. 지운 바이트를 돌려준다.
    /// </summary>
    public long DeleteUnusedEncoders(ModelSpec spec, string keepVariant)
    {
        var dir = DirectoryFor(spec);
        var keep = NeededFiles(spec, keepVariant).Select(f => f.Path).ToHashSet();
        long deleted = 0;
        foreach (var f in spec.Files.Where(f => f.Path.StartsWith("onnx/encoder_", StringComparison.Ordinal) && !keep.Contains(f.Path)))
        {
            var path = Path.Combine(dir, f.Path);
            string[] candidates = f.Path.EndsWith(".onnx", StringComparison.Ordinal)
                ? [path, path + ".part", Path.ChangeExtension(path, ".a4.onnx")]
                : [path, path + ".part"];
            foreach (var p in candidates)
            {
                var info = new FileInfo(p);
                if (!info.Exists) continue;
                deleted += info.Length;
                info.Delete();
            }
        }
        if (deleted > 0) Log.Info($"쓰지 않는 인코더를 지웠습니다: {spec.Alias} ({deleted / 1e9:0.00}GB, {keepVariant}만 남김)");
        return deleted;
    }

    /// <summary>인코더 <paramref name="variant"/>로 돌리는 데 필요한 파일 (디코더는 늘 q4).</summary>
    private static List<ModelFile> NeededFiles(ModelSpec spec, string variant) =>
        spec.FilesFor(variant).Concat(spec.FilesFor("q4").Where(f => f.Path.Contains("decoder", StringComparison.Ordinal))).Distinct().ToList();

    /// <summary>
    /// 돌리기 전에 더 받아야 할 바이트. 0이면 다 있다. 받다 만 <c>.part</c>는 이어 받으므로 뺀다
    /// (앱이 첫 실행에서 받을지 묻고 크기를 보여 줄 때, <c>carrij-server model-status</c>).
    /// </summary>
    public long RemainingBytes(ModelSpec spec, string variant)
    {
        var dir = DirectoryFor(spec);
        long remaining = 0;
        foreach (var f in NeededFiles(spec, variant))
        {
            if (IsComplete(dir, f)) continue;
            var part = new FileInfo(Path.Combine(dir, f.Path) + ".part");
            remaining += f.Size - (part.Exists && part.Length <= f.Size ? part.Length : 0);
        }
        return remaining;
    }

    /// <summary>필요한 파일이 모두 있으면 곧바로, 아니면 받은 뒤 모델 폴더를 돌려준다.</summary>
    public async Task<string> EnsureAsync(ModelSpec spec, string variant, CancellationToken ct)
    {
        var dir = DirectoryFor(spec);
        var files = NeededFiles(spec, variant);
        var missing = files.Where(f => !IsComplete(dir, f)).ToList();
        if (missing.Count == 0) return dir;

        long total = missing.Sum(f => f.Size);
        long done = 0;
        Log.Info($"모델 파일을 내려받습니다: {spec.Repo} ({missing.Count}개, {total / 1e9:0.00}GB) → {dir}");
        Progress = (0, total);
        using var http = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.None })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("carrij-server");
        var endpoint = (Environment.GetEnvironmentVariable("HF_ENDPOINT") ?? "https://huggingface.co").TrimEnd('/');
        try
        {
            foreach (var file in missing)
            {
                var url = $"{endpoint}/{spec.Repo}/resolve/{spec.Revision}/{file.Path}";
                long before = done;
                await DownloadAsync(http, url, Path.Combine(dir, file.Path), file, n => Progress = (before + n, total), ct);
                done += file.Size;
                Progress = (done, total);
            }
        }
        finally
        {
            Progress = null;
        }
        Log.Info("모델 파일을 다 받았습니다");
        return dir;
    }

    /// <summary>다 받은 파일만 그 이름으로 있다 (받는 중에는 .part). 크기만 본다: 해시는 받을 때 확인했다.</summary>
    private static bool IsComplete(string dir, ModelFile f)
    {
        var info = new FileInfo(Path.Combine(dir, f.Path));
        return info.Exists && info.Length == f.Size;
    }

    private static async Task DownloadAsync(HttpClient http, string url, string path, ModelFile file, Action<long> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var part = path + ".part";
        // 네트워크 오류는 그칠 때까지 이어 받는다 (간격은 최대 1분). 그만두면 서버가 오류 상태로 남아,
        // 공유기를 다시 켜는 정도의 끊김에도 사람이 서버를 다시 시작해야 했다 (Mac 서비스는 launchd도 다시 띄우지 않음)
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                await DownloadOnceAsync(http, url, part, file, progress, ct);
                File.Move(part, path, overwrite: true);
                return;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or ModelException { Retryable: true } && !ct.IsCancellationRequested)
            {
                var wait = TimeSpan.FromSeconds(Math.Min(60, 2 * attempt));
                Log.Warn($"{file.Path} 받기 실패 ({attempt}번째), {wait.TotalSeconds:0}초 뒤 이어서 다시 받습니다: {ex.Message}");
                await Task.Delay(wait, ct);
            }
        }
    }

    private static async Task DownloadOnceAsync(HttpClient http, string url, string part, ModelFile file, Action<long> progress, CancellationToken ct)
    {
        using var hash = file.Sha256 is not null ? IncrementalHash.CreateHash(HashAlgorithmName.SHA256) : IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        if (file.Sha256 is null) hash.AppendData(Encoding.ASCII.GetBytes($"blob {file.Size}\0"));

        long have = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (have > file.Size) have = 0;
        bool complete = have == file.Size; // 다 받고 이름을 바꾸기 전에 꺼졌다: 받을 것 없이 해시만 본다 (Range를 보내면 416)
        if (have > 0)
        {
            await using var existing = File.OpenRead(part);
            var buf = new byte[1 << 20];
            long left = have;
            int n;
            while (left > 0 && (n = await existing.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, left)), ct)) > 0)
            {
                hash.AppendData(buf, 0, n);
                left -= n;
            }
            progress(have); // 이어 받을 때 이미 받은 만큼을 곧바로 보인다 (해시를 다시 읽는 동안 0%로 보이지 않게)
        }

        if (complete)
        {
            progress(have);
            Verify(part, file, have, hash);
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (have > 0) request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(have, null);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (have > 0 && response.StatusCode == HttpStatusCode.OK)
        {
            // 서버가 이어받기를 받지 않았다: 처음부터
            File.Delete(part);
            throw new ModelException(new(
                "이어받기를 받지 않아 처음부터 다시 받습니다",
                "The server does not support resuming. Restarting the download."), retryable: true);
        }
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            File.Delete(part);
            throw new ModelException(new(
                "받던 파일이 맞지 않아 처음부터 다시 받습니다",
                "The partial file does not match. Restarting the download."), retryable: true);
        }
        response.EnsureSuccessStatusCode();

        await using (var output = new FileStream(part, have > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
        await using (var input = await response.Content.ReadAsStreamAsync(ct))
        {
            var buf = new byte[1 << 20];
            long got = have;
            int n;
            // 연결이 끊기지 않은 채 멈추면(무선 전환, 공유기의 연결 정리) 읽기가 영영 돌아오지 않는다.
            // 한동안 아무것도 오지 않으면 끊긴 것으로 보고 이어 받는다
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
            while (true)
            {
                idle.CancelAfter(StallTimeout);
                try
                {
                    n = await input.ReadAsync(buf, idle.Token);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    throw new ModelException(new(
                        $"{StallTimeout.TotalSeconds:0}초 동안 받은 것이 없습니다",
                        $"No data received for {StallTimeout.TotalSeconds:0} seconds."), retryable: true);
                }
                if (n == 0) break;
                await output.WriteAsync(buf.AsMemory(0, n), ct);
                hash.AppendData(buf, 0, n);
                got += n;
                progress(got);
                if (got > file.Size) break;
            }
        }

        long size = new FileInfo(part).Length;
        if (size < file.Size)
            throw new ModelException(new(
                $"연결이 중간에 끊겼습니다 ({size}/{file.Size}바이트)",
                $"Connection lost during download ({size}/{file.Size} bytes)."), retryable: true); // .part를 두고 이어 받는다
        Verify(part, file, size, hash);
    }

    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(60);

    private static void Verify(string part, ModelFile file, long size, IncrementalHash hash)
    {
        var digest = Convert.ToHexStringLower(hash.GetHashAndReset());
        var expected = file.Sha256 ?? file.GitSha1!;
        if (size != file.Size || digest != expected)
        {
            File.Delete(part);
            throw new ModelException(new(
                $"{file.Path}의 크기나 해시가 맞지 않습니다 ({size}바이트). 다시 시도하세요.",
                $"Incorrect size or hash for {file.Path} ({size} bytes). Try again."));
        }
    }
}
