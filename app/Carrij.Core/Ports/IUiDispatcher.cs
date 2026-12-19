namespace Carrij;

/// <summary>현재 스레드가 UI 스레드인지 확인하고 작업을 UI 스레드로 넘긴다.</summary>
public interface IUiDispatcher
{
    bool CheckAccess();
    void Post(Action action); // UI 스레드에 넣고 바로 돌아온다.
}
