using System.Text;

namespace Carrij.Server.Asr;

/// <summary>
/// GPU를 실제로 쓸 수 있는지 모델을 받기 전에 알아보는 데 쓰는 아주 작은 ONNX 모델 (입력을 그대로 내보내는 Identity 노드 하나).
/// 이것으로 WebGPU 세션을 열면 플러그인이 어댑터를 잡는다. Vulkan 로더는 있는데 쓸 수 있는 GPU가 없으면(원격 데스크톱, 가상 머신)
/// 여기서 실패하므로, GPU용 인코더(2.0은 약 1.5GB)를 받기 전에 CPU로 정한다 (설계 §4.1).
/// </summary>
internal static class WebGpuProbe
{
    public static readonly byte[] Model = Build();

    private static byte[] Build()
    {
        // ModelProto { ir_version=8, opset_import { version=17 }, graph { node { x → Identity → y }, input x, output y: float[1] } }
        byte[] ValueInfo(string name) => Concat(Str(1, name), Len(2, Len(1, Concat(Int(1, 1), Len(2, Len(1, Int(1, 1)))))));
        var node = Concat(Str(1, "x"), Str(2, "y"), Str(4, "Identity"));
        var graph = Concat(Len(1, node), Str(2, "probe"), Len(11, ValueInfo("x")), Len(12, ValueInfo("y")));
        return Concat(Int(1, 8), Len(8, Int(2, 17)), Len(7, graph));
    }

    private static byte[] Concat(params byte[][] parts) => [.. parts.SelectMany(p => p)];
    private static byte[] Tag(int field, int wire) => Varint((ulong)((field << 3) | wire));
    private static byte[] Int(int field, long value) => Concat(Tag(field, 0), Varint((ulong)value));
    private static byte[] Len(int field, byte[] data) => Concat(Tag(field, 2), Varint((ulong)data.Length), data);
    private static byte[] Str(int field, string s) => Len(field, Encoding.UTF8.GetBytes(s));

    private static byte[] Varint(ulong value)
    {
        var bytes = new List<byte>();
        do
        {
            var b = (byte)(value & 0x7F);
            value >>= 7;
            if (value != 0) b |= 0x80;
            bytes.Add(b);
        } while (value != 0);
        return [.. bytes];
    }
}
