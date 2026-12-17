using Voxt.Server.Asr;

namespace Voxt.Server.Tests;

/// <summary>
/// 앱은 <c>model-status</c>가 "다 있음"이라고 하면 묻지 않고 이 PC에서 서버를 띄운다 (설계 §7.2).
/// 틀리면 묻지 않고 수 GB를 받거나, 다 받은 모델을 또 받으라고 한다.
/// </summary>
public class ModelStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "voxt-models-" + Guid.NewGuid().ToString("N"));

    // 인코더 두 종류(q4, q4f16)와 디코더(늘 q4)
    private static readonly ModelSpec Spec = new("t", "test/model", "test/model-onnx", "rev",
    [
        new("tokenizer.json", 10),
        new("onnx/encoder_model_q4.onnx", 100),
        new("onnx/encoder_model_q4f16.onnx", 70),
        new("onnx/decoder_model_merged_q4.onnx", 50),
    ]);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private void Write(string path, long size)
    {
        var full = Path.Combine(_root, "test_model-onnx", "rev", path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        using var f = File.Create(full);
        f.SetLength(size);
    }

    [Fact]
    public void Remaining_bytes_counts_only_what_the_variant_needs_minus_partial_downloads()
    {
        var store = new ModelStore(_root);
        Assert.Equal(10 + 100 + 50, store.RemainingBytes(Spec, "q4"));
        Assert.Equal(10 + 70 + 50, store.RemainingBytes(Spec, "q4f16"));

        Write("tokenizer.json", 10);
        Write("onnx/encoder_model_q4.onnx.part", 40); // 받다 멈춤: 이어 받으므로 60만 남음
        Write("onnx/decoder_model_merged_q4.onnx", 49); // 크기가 다르면 다 받은 것이 아니다
        Assert.Equal(60 + 50, store.RemainingBytes(Spec, "q4"));

        Write("onnx/encoder_model_q4.onnx", 100);
        Write("onnx/decoder_model_merged_q4.onnx", 50);
        Assert.Equal(0, store.RemainingBytes(Spec, "q4"));
        Assert.Equal(70, store.RemainingBytes(Spec, "q4f16")); // GPU용 인코더는 따로 받아야 한다
    }
}
