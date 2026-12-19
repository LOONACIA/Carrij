using System.Text;

namespace Carrij.Server.Asr;

/// <summary>
/// ONNX 그래프의 모든 4비트 행렬곱(<c>MatMulNBits</c>) 노드에 <c>accuracy_level=4</c>를 넣는다.
/// 받은 변환본은 0(기본값)이라 CPU가 float로 계산하는데, 4면 활성값을 int8로 양자화해 계산해서 CPU에서 2~3배 빠르다
/// (결과는 측정에서 같았다, docs/DECISIONS.md). 가중치는 외부 데이터 파일에 있어 그래프 파일(수 MB)만 고쳐 쓴다.
/// protobuf를 필요한 만큼만 읽는다: ModelProto.graph(7) → GraphProto.node(1) → NodeProto.op_type(4)·attribute(5),
/// 서브그래프(If 노드의 AttributeProto.g(6)·graphs(11))도 따라 들어간다.
/// </summary>
internal static class OnnxPatch
{
    public const int AccuracyLevel = 4;

    public static byte[] SetMatMulNBitsAccuracy(byte[] model, out int patched)
    {
        int count = 0;
        var result = Rewrite(model, (field, value) => field == 7 ? RewriteGraph(value, ref count) : null);
        patched = count;
        return result;
    }

    private static byte[] RewriteGraph(ReadOnlySpan<byte> graph, ref int count)
    {
        int c = count;
        var result = Rewrite(graph, (field, value) => field == 1 ? RewriteNode(value, ref c) : null);
        count = c;
        return result;
    }

    private static byte[] RewriteNode(ReadOnlySpan<byte> node, ref int count)
    {
        string? opType = null;
        foreach (var f in Fields(node.ToArray()))
            if (f.Number == 4 && f.WireType == 2) opType = Encoding.UTF8.GetString(f.Value.Span);
        bool target = opType == "MatMulNBits";
        int c = count;
        var result = Rewrite(node, (field, value) =>
        {
            if (field != 5) return null;
            if (target && AttributeName(value) == "accuracy_level") return Array.Empty<byte>(); // 지우고 아래에서 새로 넣는다
            return Rewrite(value, (af, av) => af is 6 or 11 ? RewriteGraph(av, ref c) : null);
        }, dropEmpty: true);
        count = c;
        if (!target) return result;
        count++;
        using var ms = new MemoryStream();
        ms.Write(result);
        var attr = new MemoryStream();
        WriteBytes(attr, 1, "accuracy_level"u8);
        WriteVarintField(attr, 3, AccuracyLevel);
        WriteVarintField(attr, 20, 2); // AttributeType.INT
        WriteBytes(ms, 5, attr.ToArray());
        return ms.ToArray();
    }

    private static string? AttributeName(ReadOnlySpan<byte> attr)
    {
        foreach (var f in Fields(attr.ToArray()))
            if (f.Number == 1 && f.WireType == 2) return Encoding.UTF8.GetString(f.Value.Span);
        return null;
    }

    private delegate byte[]? Rewriter(int field, ReadOnlySpan<byte> value);

    /// <summary>길이 구분 필드를 <paramref name="rewrite"/>가 돌려준 값으로 바꿔 쓴다 (null이면 그대로, dropEmpty면 빈 값은 뺀다).</summary>
    private static byte[] Rewrite(ReadOnlySpan<byte> message, Rewriter rewrite, bool dropEmpty = false)
    {
        var bytes = message.ToArray();
        using var ms = new MemoryStream(bytes.Length + 1024);
        foreach (var f in Fields(bytes))
        {
            byte[]? replaced = f.WireType == 2 ? rewrite(f.Number, f.Value.Span) : null;
            if (replaced is null) ms.Write(bytes, f.Start, f.End - f.Start);
            else if (!(dropEmpty && replaced.Length == 0)) WriteBytes(ms, f.Number, replaced);
        }
        return ms.ToArray();
    }

    private readonly record struct Field(int Number, int WireType, int Start, int End, ReadOnlyMemory<byte> Value);

    private static IEnumerable<Field> Fields(byte[] b)
    {
        int pos = 0;
        while (pos < b.Length)
        {
            int start = pos;
            ulong tag = ReadVarint(b, ref pos);
            int number = (int)(tag >> 3), wire = (int)(tag & 7);
            ReadOnlyMemory<byte> value = default;
            switch (wire)
            {
                case 0: ReadVarint(b, ref pos); break;
                case 1: pos += 8; break;
                case 5: pos += 4; break;
                case 2:
                    int len = checked((int)ReadVarint(b, ref pos));
                    value = new ReadOnlyMemory<byte>(b, pos, len);
                    pos += len;
                    break;
                default:
                    throw new ModelException(new(
                        $"지원하지 않는 protobuf 와이어 형식 {wire}",
                        $"Unsupported protobuf wire type {wire}."));
            }
            if (pos > b.Length) throw new ModelException(new("ONNX 파일이 잘렸습니다.", "The ONNX file is truncated."));
            yield return new Field(number, wire, start, pos, value);
        }
    }

    private static ulong ReadVarint(byte[] b, ref int pos)
    {
        ulong v = 0;
        for (int shift = 0; ; shift += 7)
        {
            if (pos >= b.Length || shift > 63)
                throw new ModelException(new(
                    "ONNX 파일이 잘렸습니다.",
                    "The ONNX file is truncated."));
            byte x = b[pos++];
            v |= (ulong)(x & 0x7F) << shift;
            if ((x & 0x80) == 0) return v;
        }
    }

    private static void WriteVarint(Stream s, ulong v)
    {
        while (v >= 0x80)
        {
            s.WriteByte((byte)(v | 0x80));
            v >>= 7;
        }
        s.WriteByte((byte)v);
    }

    private static void WriteVarintField(Stream s, int field, long value)
    {
        WriteVarint(s, (ulong)field << 3);
        WriteVarint(s, (ulong)value);
    }

    private static void WriteBytes(Stream s, int field, ReadOnlySpan<byte> value)
    {
        WriteVarint(s, ((ulong)field << 3) | 2);
        WriteVarint(s, (ulong)value.Length);
        s.Write(value);
    }
}
