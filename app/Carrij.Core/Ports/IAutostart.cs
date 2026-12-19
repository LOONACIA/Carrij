namespace Carrij;

public enum AutostartState
{
    Off,
    On,
    /// <summary>다른 위치의 carrij.exe가 등록돼 있다 (예: Release 빌드).</summary>
    OtherPath,
    /// <summary>등록은 돼 있지만 작업 관리자의 시작 앱에서 "사용 안 함"으로 꺼져 있다.</summary>
    DisabledInTaskManager,
}

public interface IAutostart
{
    AutostartState GetState();
    void Enable();
    void Disable();
    string Command { get; }
}
