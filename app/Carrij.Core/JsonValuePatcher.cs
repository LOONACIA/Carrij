using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Carrij;

/// <summary>
/// JSON 문서에서 값 하나만 바꾼다 (트레이에서 바꾼 설정 저장용).
/// 사용자가 적은 주석과 서식을 지키기 위해 문서를 다시 쓰지 않고 그 자리의 글자만 바꾸거나 끼워 넣는다.
/// 경로 중간에 객체가 아닌 값이 있을 때만 문서를 다시 쓴다 (이때는 주석이 사라진다).
/// </summary>
public static class JsonValuePatcher
{
    private static readonly JsonReaderOptions ReaderOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions CompactOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly JsonSerializerOptions IndentedOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly record struct Frame(string? Name, bool IsObject);

    /// <param name="path">속성 이름 경로. 예: ["server", "model"]</param>
    /// <exception cref="JsonException">문서 형식이 잘못됐거나 최상위가 객체가 아닐 때</exception>
    public static string SetValue(string json, IReadOnlyList<string> path, JsonNode? value)
    {
        if (path.Count == 0) throw new ArgumentException("경로가 비어 있습니다.", nameof(path));
        byte[] utf8 = Encoding.UTF8.GetBytes(json);
        using (var document = JsonDocument.Parse(utf8, DocumentOptions))
        {
            // 잘못된 문서는 고치지 않고 거부한다
            if (document.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException(UiText.Current.InvalidRoot);
        }

        // 1. 값이 있으면 그 자리만 바꾼다
        if (FindValue(utf8, path) is var (start, end))
            return Splice(utf8, start, end, Literal(value));

        // 2. 없으면 가장 깊이 있는 부모 객체에 끼워 넣는다 (필요한 중간 객체는 함께 만든다)
        for (int k = path.Count - 1; k >= 0; k--)
        {
            var parentPath = path.Take(k).ToList();
            if (FindObject(utf8, parentPath) is not var (open, firstProperty)) continue;
            if (FindValue(utf8, path.Take(k + 1).ToList()) is not null) break; // 객체가 아닌 값이 길을 막고 있음 → 3
            JsonNode? nested = value?.DeepClone();
            for (int j = path.Count - 1; j > k; j--) nested = new JsonObject { [path[j]] = nested };
            string member = $"{Literal(JsonValue.Create(path[k]))}: {Literal(nested)}";
            return Insert(utf8, open, firstProperty, member);
        }

        // 3. 경로 중간이 객체가 아니면(예: "server": null) 문서를 다시 쓴다
        var root = (JsonObject)JsonNode.Parse(json, documentOptions: DocumentOptions)!;
        JsonObject node = root;
        foreach (var key in path.Take(path.Count - 1))
        {
            if (node[key] is not JsonObject child)
            {
                child = new JsonObject();
                node[key] = child;
            }
            node = child;
        }
        node[path[^1]] = value?.DeepClone();
        return root.ToJsonString(IndentedOptions);
    }

    private static string Literal(JsonNode? node) => node?.ToJsonString(CompactOptions) ?? "null";

    private static string Splice(byte[] utf8, int start, int end, string text)
    {
        byte[] insert = Encoding.UTF8.GetBytes(text);
        var result = new byte[start + insert.Length + (utf8.Length - end)];
        utf8.AsSpan(0, start).CopyTo(result);
        insert.CopyTo(result.AsSpan(start));
        utf8.AsSpan(end).CopyTo(result.AsSpan(start + insert.Length));
        return Encoding.UTF8.GetString(result);
    }

    /// <summary>객체의 첫 속성 앞에 끼워 넣는다. 첫 속성이 한 줄을 차지하면 같은 들여쓰기로 새 줄을 만든다.</summary>
    private static string Insert(byte[] utf8, int open, int? firstProperty, string member)
    {
        if (firstProperty is not int first) return Splice(utf8, open + 1, open + 1, $" {member} ");
        int lineStart = first;
        while (lineStart > 0 && utf8[lineStart - 1] is (byte)' ' or (byte)'\t') lineStart--;
        bool ownLine = lineStart == 0 || utf8[lineStart - 1] == (byte)'\n';
        if (!ownLine) return Splice(utf8, first, first, $"{member}, ");
        string indent = Encoding.UTF8.GetString(utf8, lineStart, first - lineStart);
        string newline = utf8.AsSpan().IndexOf("\r\n"u8) >= 0 ? "\r\n" : "\n";
        return Splice(utf8, first, first, $"{member},{newline}{indent}");
    }

    /// <summary>경로에 해당하는 값의 바이트 범위 [Start, End). 없으면 null.</summary>
    private static (int Start, int End)? FindValue(byte[] utf8, IReadOnlyList<string> path)
    {
        var reader = new Utf8JsonReader(utf8, ReaderOptions);
        var frames = new List<Frame>();
        string? pendingName = null;
        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.PropertyName:
                    string name = reader.GetString()!;
                    if (name == path[^1] && IsAt(frames, path, path.Count - 1))
                    {
                        reader.Read();
                        long start = reader.TokenStartIndex;
                        if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray) reader.Skip();
                        return ((int)start, (int)reader.BytesConsumed);
                    }
                    pendingName = name;
                    break;
                case JsonTokenType.StartObject:
                case JsonTokenType.StartArray:
                    frames.Add(new Frame(pendingName, reader.TokenType == JsonTokenType.StartObject));
                    pendingName = null;
                    break;
                case JsonTokenType.EndObject:
                case JsonTokenType.EndArray:
                    frames.RemoveAt(frames.Count - 1);
                    break;
                default:
                    pendingName = null;
                    break;
            }
        }
        return null;
    }

    /// <summary>경로의 객체를 찾아 여는 중괄호 위치와 첫 속성 위치를 돌려준다. 빈 경로는 최상위 객체.</summary>
    private static (int Open, int? FirstProperty)? FindObject(byte[] utf8, IReadOnlyList<string> objectPath)
    {
        var reader = new Utf8JsonReader(utf8, ReaderOptions);
        var frames = new List<Frame>();
        string? pendingName = null;
        int open = -1;
        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.PropertyName:
                    if (open >= 0 && frames.Count == objectPath.Count + 1) return (open, (int)reader.TokenStartIndex);
                    pendingName = reader.GetString();
                    break;
                case JsonTokenType.StartObject:
                case JsonTokenType.StartArray:
                    frames.Add(new Frame(pendingName, reader.TokenType == JsonTokenType.StartObject));
                    pendingName = null;
                    if (open < 0 && IsAt(frames, objectPath, objectPath.Count)) open = (int)reader.TokenStartIndex;
                    break;
                case JsonTokenType.EndObject:
                case JsonTokenType.EndArray:
                    if (open >= 0 && frames.Count == objectPath.Count + 1) return (open, null); // 빈 객체
                    frames.RemoveAt(frames.Count - 1);
                    break;
                default:
                    pendingName = null;
                    break;
            }
        }
        return null;
    }

    /// <summary>지금 열린 컨테이너들이 최상위 객체부터 names[..count]까지의 객체들인지.</summary>
    private static bool IsAt(List<Frame> frames, IReadOnlyList<string> names, int count)
    {
        if (frames.Count != count + 1) return false;
        for (int i = 0; i < frames.Count; i++)
        {
            if (!frames[i].IsObject) return false;
            if (i > 0 && frames[i].Name != names[i - 1]) return false;
        }
        return true;
    }
}
