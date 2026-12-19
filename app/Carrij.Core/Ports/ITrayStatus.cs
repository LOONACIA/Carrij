namespace Carrij;

/// <summary>트레이 아이콘에 앱 상태를 표시하고 알림을 띄운다.</summary>
public interface ITrayStatus
{
    void SetStatus(string status);
    void ShowNotice(string title, string text);
}
