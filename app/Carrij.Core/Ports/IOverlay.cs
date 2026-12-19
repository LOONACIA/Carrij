namespace Carrij;

public enum OverlayKind { Recording, Working, Success, Info, Warning, Error }

/// <summary>포커스를 가져가지 않고 받아쓰기 상태와 마이크 입력 레벨을 보여 준다.</summary>
public interface IOverlay
{
    void ShowStatus(OverlayKind kind, string message, string? detail = null, TimeSpan? autoHide = null);
    void SetDetail(string detail);
    void SetLevel(float level);
    void HideNow();
}
