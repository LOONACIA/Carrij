using System.Text.Json.Nodes;

namespace Carrij.Server.Asr;

/// <summary>
/// <c>carrij-server model-status</c>: 모델을 다 받아 두었는지와 더 받을 바이트를 JSON 한 줄로 알린다.
/// 앱이 이 PC에서 서버를 띄우기 전에 묻는다: 모델이 없으면 받을지 사용자에게 묻고 크기를 보여 준다 (설계 §7.2).
/// 출력: <c>{"model":"2.0","ready":false,"download_bytes":2290000000,"installed":[{"model":"nano","bytes":…}]}</c>.
/// 받지 않는 모델(fake, 폴더)은 늘 ready. installed는 받아 둔(받다 만 것 포함) 모델과 차지하는 바이트 (설정 창의 받은 모델 지우기).
/// 같은 파일에 <c>model-delete</c>(받은 모델 지우기)와 <c>set-model</c>(원격 서버가 쓸 모델 정하기).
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
        var store = new ModelStore(opt.ModelsDir ?? ModelStore.DefaultRoot());
        if (ModelStore.Find(opt.Model) is { } spec)
        {
            // 서버가 실제로 받을 인코더와 같게: GPU를 쓸 수 없으면 CPU용 (OnnxAsrEngine.Load)
            bool gpu = OnnxAsrEngine.WantsWebGpu(opt.Device) && OnnxAsrEngine.FindUsableWebGpu() is not null;
            remaining = store.RemainingBytes(spec, gpu ? "q4f16" : "q4");
        }
        Console.WriteLine(new JsonObject
        {
            ["model"] = opt.Model,
            ["ready"] = remaining == 0,
            ["download_bytes"] = remaining,
            ["installed"] = new JsonArray([.. store.Installed().Select(m => (JsonNode)new JsonObject { ["model"] = m.Spec.Alias, ["bytes"] = m.Bytes })]),
        }.ToJsonString());
        return 0;
    }

    /// <summary><c>carrij-server model-delete 모델 [--models-dir 폴더]</c>: 받은 모델 폴더를 지운다. 쓰는 중인지는 부르는 쪽(앱)이 확인한다.</summary>
    public static int Delete(string[] args)
    {
        if (args.Length == 0 || ModelStore.Find(args[0]) is not { } spec)
        {
            Console.Error.WriteLine(ServerText.Terminal(
                $"사용법: carrij-server model-delete <{string.Join("|", ModelStore.Catalog.Select(m => m.Alias))}> [--models-dir 폴더]",
                $"Usage: carrij-server model-delete <{string.Join("|", ModelStore.Catalog.Select(m => m.Alias))}> [--models-dir DIR]"));
            return 2;
        }
        string? dir = args is [_, "--models-dir", var d] ? d : null;
        try
        {
            bool deleted = new ModelStore(dir ?? ModelStore.DefaultRoot()).Delete(spec);
            Console.WriteLine(new JsonObject { ["model"] = spec.Alias, ["deleted"] = deleted }.ToJsonString());
            return 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(ServerText.Terminal(
                $"지우지 못했습니다 (쓰는 중일 수 있음): {e.Message}",
                $"Couldn't delete the model. It may be in use: {e.Message}"));
            return 1;
        }
    }

    /// <summary><c>carrij-server set-model 모델 [--state-dir 폴더]</c>: 원격 서버가 다음 시작부터 쓸 모델 (한 줄 설치의 CARRIJ_MODEL).</summary>
    public static int SetModel(string[] args)
    {
        if (args.Length == 0 || !SwitchableEngine.Choices.Contains(args[0]))
        {
            Console.Error.WriteLine(ServerText.Terminal(
                $"사용법: carrij-server set-model <{string.Join("|", SwitchableEngine.Choices)}> [--state-dir 폴더]",
                $"Usage: carrij-server set-model <{string.Join("|", SwitchableEngine.Choices)}> [--state-dir DIR]"));
            return 2;
        }
        string? dir = args is [_, "--state-dir", var d] ? d : null;
        try
        {
            new Carrij.Server.Pairing.StateDir(dir ?? Carrij.Server.Pairing.StateDir.DefaultPath()).SaveModel(args[0]);
            Console.WriteLine(ServerText.Terminal(
                $"원격 서버의 모델: {args[0]} (서버를 다시 시작하면 적용)",
                $"Remote server model: {args[0]} (takes effect after restart)"));
            return 0;
        }
        catch (Exception e) when (e is Carrij.Server.Pairing.StateFileException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(e is Carrij.Server.Pairing.StateFileException stateError ? stateError.Text.ForTerminal : e.Message);
            return 1;
        }
    }
}
