using System.Text.Json.Nodes;

namespace Carrij.Client;

/// <summary>
/// 연결할 서버를 설정에 쓴다 (설계 §6.7). 원격 서버에서 "이 PC"로 바꿀 때 원격 서버의 주소·토큰을 지우지 않고
/// <see cref="ServerSettings.Remembered"/>에 옮겨 둔다: 지우면 다시 원격으로 돌아갈 때 서버에서 코드를 새로 받아야 했다.
/// </summary>
public static class ServerConnection
{
    /// <summary><paramref name="url"/>이 null이면 이 PC에서 실행. 바로 저장한다 (토큰을 잃지 않게).</summary>
    public static void Connect(SettingsService service, string? url, string? token, string? id, string? name, string? deviceId = null)
    {
        var s = service.Current.Server;
        if (url is null)
        {
            // 이 PC를 고른 것은 모델을 받는 데 동의한 것 (설정 창이 크기를 보이고 물은 뒤에 부른다)
            if (!s.RunLocal) service.Set(["server", "runLocal"], true, c => c.Server.RunLocal = true);
            if (!string.IsNullOrWhiteSpace(s.Url) && !string.IsNullOrEmpty(s.Token))
            {
                var remembered = new RememberedServer { Url = s.Url, Token = s.Token, Id = s.Id, Name = s.Name };
                service.Set(["server", "remembered"], new JsonObject
                {
                    ["url"] = remembered.Url, ["token"] = remembered.Token, ["id"] = remembered.Id, ["name"] = remembered.Name,
                }, c => c.Server.Remembered = remembered);
            }
        }
        else if (s.Remembered is not null)
        {
            service.Set(["server", "remembered"], null, c => c.Server.Remembered = null);
        }
        service.Set(["server", "url"], url, c => c.Server.Url = url);
        service.Set(["server", "token"], token, c => c.Server.Token = token);
        service.Set(["server", "id"], id, c => c.Server.Id = id);
        service.Set(["server", "name"], name, c => c.Server.Name = name);
        if (deviceId is not null) service.Set(["server", "deviceId"], deviceId, c => c.Server.DeviceId = deviceId);
        service.Flush();
    }

    /// <summary>기억해 둔 원격 서버가 있으면 그것으로 되돌린다.</summary>
    public static bool RestoreRemembered(SettingsService service)
    {
        if (service.Current.Server.Remembered is not { Url: { Length: > 0 } url, Token: { Length: > 0 } token } r) return false;
        Connect(service, url, token, r.Id, r.Name);
        return true;
    }

    /// <summary>"연결 끊기": 원격 서버의 주소·토큰과 기억을 모두 지우고 고르기 전 상태로 (이 PC 서버도 켜지 않는다).</summary>
    public static void Disconnect(SettingsService service)
    {
        Connect(service, null, null, null, null); // 원격 → 기억으로 옮긴 뒤
        service.Set(["server", "remembered"], null, c => c.Server.Remembered = null); // 기억도 지운다
        service.Set(["server", "runLocal"], false, c => c.Server.RunLocal = false);
        service.Flush();
    }

    /// <summary>서버가 이 PC의 연결을 끊었으면(토큰 거부) 기억도 지운다.</summary>
    public static void Forget(SettingsService service)
    {
        if (service.Current.Server.Remembered is null) return;
        service.Set(["server", "remembered"], null, c => c.Server.Remembered = null);
        service.Flush();
    }
}
