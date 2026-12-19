using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Carrij.Server.Asr;

namespace Carrij.Server.Tests;

/// <summary>
/// GPU를 쓸 수 있는지는 이 작은 모델로 세션을 열어 본다. 모델 바이트가 깨지면 시험이 늘 실패해
/// GPU가 있는 PC도 말없이 CPU로 돈다. 그래서 모델 자체가 올바른 ONNX인지 CPU로 확인한다.
/// </summary>
public class WebGpuProbeTests
{
    [Fact]
    public void Probe_model_is_a_valid_onnx_identity()
    {
        using var session = new InferenceSession(WebGpuProbe.Model);
        var input = new DenseTensor<float>(new[] { 3.5f }, [1]);
        using var results = session.Run([NamedOnnxValue.CreateFromTensor("x", input)]);
        Assert.Equal([3.5f], results.Single(r => r.Name == "y").AsEnumerable<float>().ToArray());
    }
}
