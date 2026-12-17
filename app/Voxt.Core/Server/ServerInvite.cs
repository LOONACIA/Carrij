using System.Security.Cryptography;

namespace Voxt.Server;

/// <summary>
/// 명령으로 연결하기 (설계 §6.7): 일회용 비밀값을 만들어 Mac에 붙여 넣을 명령에 넣고, 서버가 그 값으로 페어링을 열면
/// 같은 네트워크에서 찾아 저절로 페어링한다. 6자리 코드를 서버에서 읽어 와 입력하는 왕복을 없앤다.
/// 서버는 값을 6자리 코드와 같은 자리에 두므로 한 번만 쓰이고, 틀린 횟수도 함께 센다.
/// </summary>
public sealed class ServerInvite
{
    /// <summary>서버(<c>pair --accept</c>)가 여는 시간과 같다. 설치까지 기다리므로 코드보다 길다.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan SearchDuration = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan RoundGap = TimeSpan.FromSeconds(2);
    /// <summary>다른 코드가 열린 서버(다른 사람이 페어링 중)에는 몇 번만 보낸다: 그쪽 틀린 횟수를 다 쓰지 않게.</summary>
    private const int MaxWrongPerServer = 2;

    // 헷갈리는 글자(0·O·1·I·L)를 뺀 32자: 20자면 100비트
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const int SecretLength = 20;

    private readonly Func<Uri, string, CancellationToken, Task<PairResult>> _pair;
    private readonly Func<CancellationToken, Task<IReadOnlyList<DiscoveredServer>>> _browse;
    private readonly CancellationTokenSource _cts = new();
    private readonly Dictionary<string, int> _wrong = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(Uri BaseUri, string Name)> _targets = [];

    /// <param name="browse">서버 찾기 (앱에서는 mDNS 3초). 시험에서 바꿔 넣는다: 같은 PC에서 띄운 서버는 mDNS로 보이지 않는다.</param>
    public ServerInvite(Func<Uri, string, CancellationToken, Task<PairResult>> pair,
        Func<CancellationToken, Task<IReadOnlyList<DiscoveredServer>>> browse)
    {
        _pair = pair;
        _browse = browse;
        Secret = string.Concat(Enumerable.Range(0, SecretLength).Select(_ => Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)]));
        Expires = DateTime.UtcNow + Lifetime;
    }

    public string Secret { get; }
    public DateTime Expires { get; }
    public bool Expired => DateTime.UtcNow >= Expires;

    /// <summary>처음 설치하거나 업데이트하면서 연결: Mac 터미널에 붙여 넣는 한 줄. 서버가 쓸 모델(<paramref name="model"/>)도 정한다.</summary>
    public string InstallCommand(string model) =>
        $"curl -fsSL {Updater.RepoUrl}/releases/latest/download/voxt-server-setup.sh | VOXT_MODEL={model} VOXT_PAIR={Secret} sh";

    /// <summary>앱에서 업데이트할 수 없는 서버(옛 서버, 손으로 띄운 서버)를 Mac 터미널에서 업데이트하는 한 줄. 설정·연결·모델은 그대로 둔다.</summary>
    public static string UpdateCommand => $"curl -fsSL {Updater.RepoUrl}/releases/latest/download/voxt-server-setup.sh | sh";

    /// <summary>이미 설치한 서버에 이 PC만 더 연결.</summary>
    public string PairCommand => $"sh ~/voxt-server/pair.sh --accept {Secret}";

    public void Cancel() => _cts.Cancel();

    /// <summary>
    /// 찾기와 함께 매번 보내 볼 서버 (코드 입력 화면을 연 서버). 주소로 연결한 서버처럼 같은 네트워크 찾기에 보이지 않아도 닿게.
    /// </summary>
    public void AddTarget(Uri baseUri, string name)
    {
        lock (_targets)
            if (!_targets.Any(t => t.BaseUri == baseUri)) _targets.Add((baseUri, name));
    }

    /// <summary>
    /// 찾고(3초) 찾은 서버마다 비밀값을 보내 보기를 페어링되거나 만료·취소될 때까지 되풀이한다.
    /// 아직 명령을 실행하기 전이면 서버는 "열려 있지 않음"이라 답하고 횟수도 세지 않는다.
    /// </summary>
    /// <returns>페어링한 서버(주소·이름)와 결과. 만료·취소면 null.</returns>
    public async Task<(Uri BaseUri, string Name, PairResult Result)?> RunAsync()
    {
        var ct = _cts.Token;
        while (!ct.IsCancellationRequested && !Expired)
        {
            IReadOnlyList<DiscoveredServer> found;
            try
            {
                found = await _browse(ct);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (Exception ex)
            {
                Log.Warn($"명령으로 연결: 서버 찾기 오류: {ex.Message}");
                found = [];
            }
            List<(Uri BaseUri, string Name)> candidates;
            lock (_targets) candidates = [.. _targets];
            candidates.AddRange(found.Select(s => (s.BaseUri, s.Name)).Where(s => !candidates.Any(c => c.BaseUri == s.BaseUri)));
            foreach (var server in candidates)
            {
                if (ct.IsCancellationRequested) return null;
                var key = server.BaseUri.ToString();
                if (_wrong.GetValueOrDefault(key) >= MaxWrongPerServer) continue;
                try
                {
                    var result = await _pair(server.BaseUri, Secret, ct);
                    return (server.BaseUri, server.Name, result);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return null;
                }
                catch (ServerRejectedException ex) when (ex.Type is "pairing_wrong_code" or "pairing_locked")
                {
                    _wrong[key] = _wrong.GetValueOrDefault(key) + 1;
                }
                catch (Exception)
                {
                    // 열려 있지 않음(아직 명령 전)·연결 오류: 다음 차례에 다시
                }
            }
            try
            {
                await Task.Delay(RoundGap, ct);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }
        return null;
    }
}
