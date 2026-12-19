using System.Text;
using System.Text.Json;

namespace Carrij.Server.Asr;

/// <summary>
/// tokenizer.json에서 프롬프트 토큰을 찾고, 생성한 토큰을 글로 되돌린다.
/// 되돌리기: ▁ → 공백, &lt;0xNN&gt;은 바이트로, 특수 토큰은 빼고, 맨 앞 공백 하나를 지운다.
/// </summary>
internal sealed class Tokenizer
{
    private readonly Dictionary<int, string> _pieces = new();
    private readonly Dictionary<string, int> _ids = new();
    private readonly HashSet<int> _special = new();

    public Tokenizer(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
        foreach (var p in doc.RootElement.GetProperty("model").GetProperty("vocab").EnumerateObject())
        {
            _pieces[p.Value.GetInt32()] = p.Name;
            _ids[p.Name] = p.Value.GetInt32();
        }
        foreach (var t in doc.RootElement.GetProperty("added_tokens").EnumerateArray())
        {
            int id = t.GetProperty("id").GetInt32();
            _ids[t.GetProperty("content").GetString()!] = id;
            if (t.GetProperty("special").GetBoolean()) _special.Add(id);
        }
        Eos = Id("<|endoftext|>");
    }

    public int Eos { get; }

    private int Id(string token) =>
        _ids.TryGetValue(token, out var id) ? id : throw new ModelException(new(
            $"tokenizer.json에 {token}이(가) 없습니다.",
            $"Missing token in tokenizer.json: {token}."));

    /// <summary>
    /// 디코더 프롬프트: ▁ &lt;|startofcontext|&gt; &lt;|startoftranscript|&gt; &lt;|pnc|&gt; &lt;|clean·verbatim|&gt; &lt;|언어|&gt;.
    /// transformers의 apply_transcription_request와 같다 (언어 auto는 &lt;|unklang|&gt;).
    /// </summary>
    public long[] Prompt(string language, string mode) =>
    [
        Id("▁"), Id("<|startofcontext|>"), Id("<|startoftranscript|>"), Id("<|pnc|>"),
        Id(mode == "verbatim" ? "<|verbatim|>" : "<|clean|>"),
        Id(language == "auto" ? "<|unklang|>" : $"<|{language}|>"),
    ];

    public string Decode(IEnumerable<int> ids)
    {
        var bytes = new List<byte>();
        foreach (var id in ids)
        {
            if (_special.Contains(id) || !_pieces.TryGetValue(id, out var piece)) continue;
            if (piece.Length == 6 && piece.StartsWith("<0x", StringComparison.Ordinal) && piece.EndsWith('>'))
                bytes.Add(Convert.ToByte(piece[3..5], 16));
            else
                bytes.AddRange(Encoding.UTF8.GetBytes(piece.Replace('▁', ' ')));
        }
        var s = Encoding.UTF8.GetString(bytes.ToArray());
        return (s.StartsWith(' ') ? s[1..] : s).Trim();
    }
}
