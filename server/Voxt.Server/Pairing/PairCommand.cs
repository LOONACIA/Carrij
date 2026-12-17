namespace Voxt.Server.Pairing;

/// <summary>
/// <c>voxt-server pair</c>: 원격 서버에 기기를 페어링하는 코드를 보여 준다 (설계 §6.7).
/// 실행 중인 서버와 직접 통신하지 않는다. 상태 폴더에 코드를 쓰고, 서버가 그 코드로 페어링하면 남기는 표시를 기다린다.
/// </summary>
internal static class PairCommand
{
    public const string Usage = """
        voxt-server pair [--state-dir 폴더] [--list | --remove 이름 | --accept 비밀값 | --open] [--json]

          (옵션 없음)       페어링 코드를 받는다. 5분 동안 유효하고, 연결되면 끝난다
          --accept 비밀값   PC의 voxt가 복사해 준 명령에 든 값으로 페어링을 연다. PC가 저절로 연결한다 (30분)
          --list            페어링한 기기 목록
          --remove 이름     이 기기의 연결을 끊는다 (이름 또는 ID)
          --open            코드를 열고 기다리지 않고 끝난다 (voxt 앱이 설정 창에 코드를 보일 때)
          --json            --open·--list의 결과를 JSON 한 줄로
          --state-dir 폴더  서버의 --state-dir과 같게
        """;

    public static int Run(string[] args)
    {
        string? stateDir = null, remove = null, accept = null;
        bool list = false, open = false, json = false;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--state-dir" when i + 1 < args.Length: stateDir = args[++i]; break;
                case "--remove" when i + 1 < args.Length: remove = args[++i]; break;
                case "--accept" when i + 1 < args.Length: accept = args[++i]; break;
                case "--list": list = true; break;
                case "--open": open = true; break;
                case "--json": json = true; break;
                case "-h" or "--help":
                    Console.WriteLine(Usage);
                    return 0;
                default:
                    Console.Error.WriteLine($"알 수 없는 옵션: {args[i]}\n\n{Usage}");
                    return 2;
            }
        }
        var state = new StateDir(stateDir ?? StateDir.DefaultPath());
        try
        {
            if (accept is not null) return Accept(state, accept);
            if (open) return Open(state, json);
            if (list && json) return ListJson(state);
            return Run(state, list, remove);
        }
        catch (StateFileException e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }

    private static string When(double? ts) =>
        ts is { } t and > 0 ? DateTimeOffset.FromUnixTimeMilliseconds((long)(t * 1000)).ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "-";

    private static int Run(StateDir state, bool list, string? remove)
    {
        if (list)
        {
            var devices = state.Devices();
            if (devices.Count == 0) Console.WriteLine("페어링한 기기가 없습니다.");
            foreach (var d in devices)
                Console.WriteLine($"{d.Name}  (ID {d.Id}, 페어링 {When(d.PairedAt)}, 마지막 사용 {When(d.LastSeen)})");
            return 0;
        }

        if (remove is not null)
        {
            var removed = state.RemoveDevice(remove);
            if (removed.Count == 0)
            {
                Console.WriteLine($"'{remove}' 기기가 없습니다. --list로 확인하세요.");
                return 1;
            }
            foreach (var d in removed) Console.WriteLine($"연결을 끊었습니다: {d.Name} (ID {d.Id})");
            return 0;
        }

        var code = state.OpenPairing();
        var spaced = string.Join(' ', code[..3].ToCharArray()) + "   " + string.Join(' ', code[3..].ToCharArray());
        Console.WriteLine();
        Console.WriteLine($"    {spaced}");
        Console.WriteLine();
        Console.WriteLine($"voxt 설정 창의 '음성 인식 서버'를 '원격 서버'로 바꾸고 '찾기'에서 이 서버를 골라 위 코드를 입력하세요. ({StateDir.CodeTtl.TotalMinutes:0}분 동안 유효)");
        Console.WriteLine("서버가 실행 중이어야 합니다. 그만두려면 Ctrl+C.");
        Console.WriteLine("다음부터는 코드 없이: PC 설정 창의 연결 화면에 보이는 명령(pair.sh --accept …)을 복사해 이 터미널에 붙여 넣으면 저절로 연결됩니다.");
        return Wait(state);
    }

    /// <summary>앱이 설정 창에 보일 코드: 열고 바로 끝난다. 연결은 앱이 기기 목록으로 본다.</summary>
    private static int Open(StateDir state, bool json)
    {
        var code = state.OpenPairing();
        var expires = DateTimeOffset.UtcNow + StateDir.CodeTtl;
        Console.WriteLine(json
            ? new System.Text.Json.Nodes.JsonObject { ["code"] = code, ["expires"] = expires.ToUnixTimeSeconds() }.ToJsonString()
            : code);
        return 0;
    }

    private static int ListJson(StateDir state)
    {
        var array = new System.Text.Json.Nodes.JsonArray();
        foreach (var d in state.Devices())
            array.Add(new System.Text.Json.Nodes.JsonObject { ["id"] = d.Id, ["name"] = d.Name, ["paired_at"] = d.PairedAt, ["last_seen"] = d.LastSeen });
        Console.WriteLine(new System.Text.Json.Nodes.JsonObject { ["devices"] = array }.ToJsonString());
        return 0;
    }

    private static int Accept(StateDir state, string secret)
    {
        if (!StateDir.IsInviteSecret(secret))
        {
            Console.Error.WriteLine("비밀값이 잘못됐습니다. PC의 voxt 설정 창에서 명령을 다시 복사하세요.");
            return 2;
        }
        state.AcceptInvite(secret);
        Console.WriteLine($"PC의 voxt가 이 서버를 찾아 저절로 연결합니다. PC의 설정 창을 열어 두세요. ({StateDir.InviteTtl.TotalMinutes:0}분 동안 유효)");
        Console.WriteLine("그만두려면 Ctrl+C.");
        return Wait(state);
    }

    /// <summary>열어 둔 페어링이 쓰이거나 만료되거나 Ctrl+C까지 기다린다.</summary>
    private static int Wait(StateDir state)
    {
        using var cancelled = new ManualResetEventSlim();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancelled.Set();
        };
        while (!cancelled.Wait(500))
        {
            var current = state.PairingState();
            if (current is null)
            {
                Console.WriteLine("코드가 여러 번 틀렸거나 만료돼 폐기됐습니다. 다시 실행하세요.");
                return 1;
            }
            if (current["used_by"]?.GetValue<string>() is { Length: > 0 } usedBy)
            {
                state.ClosePairing();
                Console.WriteLine($"연결됨: {usedBy}");
                return 0;
            }
            if (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0 > (current["expires"]?.GetValue<double>() ?? 0))
            {
                state.ClosePairing();
                Console.WriteLine("코드가 만료됐습니다. 다시 실행하세요.");
                return 1;
            }
        }
        state.ClosePairing();
        Console.WriteLine("\n페어링을 닫았습니다.");
        return 130;
    }
}
