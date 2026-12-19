namespace Carrij;

/// <summary>전역 단축키를 감지하고 설정에서 새 단축키를 입력받는다.</summary>
public interface IHotkeySource : IDisposable
{
    void Start(); // 실패하면 예외
    void Reinstall();
    void BeginCapture(Action<IReadOnlyList<int>> onProgress, Action<IReadOnlyList<int>?> onDone);
    void CancelCapture();
}
