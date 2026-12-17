namespace Voxt.Input;

/// <summary>
/// 운영체제 권한이 없어 키보드 훅을 켜지 못함 (macOS: 입력 모니터링 등). 메시지는 사용자에게 보일 안내,
/// <see cref="SettingsUri"/>는 허용할 곳을 여는 주소 (설정 창의 "시스템 설정 열기").
/// </summary>
public sealed class HotkeyPermissionException(string message, string settingsUri) : InvalidOperationException(message)
{
    public string SettingsUri { get; } = settingsUri;
}
