using System.Text.Json.Nodes;

namespace VoxtServer.Asr;

/// <summary>
/// <c>voxt-server model-status</c>: 모델을 다 받아 두었는지와 더 받을 바이트를 JSON 한 줄로 알린다.
/// 앱이 이 PC에서 서버를 띄우기 전에 묻는다: 모델이 없으면 받을지 사용자에게 묻고 크기를 보여 준다 (설계 §7.2).
/// 출력: <c>{"model":"2.0","ready":false,"download_bytes":2290000000}</c>. 받지 않는 모델(fake, 폴더)은 늘 ready.
/// </summary>
internal static class ModelStatusCommand
{
    public static int Run(string[] args)
    {
        ServerOptions opt;
        try
        {
            opt = ServerOptions.Parse(args);
        }
        catch (ArgumentException e)
        {
            Console.Error.WriteLine(e.Message);
            return 2;
        }
        long remaining = 0;
        if (ModelStore.Find(opt.Model) is { } spec)
        {
            var store = new ModelStore(opt.ModelsDir ?? ModelStore.DefaultRoot());
            remaining = store.RemainingBytes(spec, OnnxAsrEngine.WantsWebGpu(opt.Device) ? "q4f16" : "q4");
        }
        Console.WriteLine(new JsonObject
        {
            ["model"] = opt.Model,
            ["ready"] = remaining == 0,
            ["download_bytes"] = remaining,
        }.ToJsonString());
        return 0;
    }
}
