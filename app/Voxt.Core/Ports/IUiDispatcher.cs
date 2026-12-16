namespace Voxt;

public interface IUiDispatcher
{
    bool CheckAccess();
    void Post(Action action); // UI 스레드에 넣고 바로 돌아온다.
}
