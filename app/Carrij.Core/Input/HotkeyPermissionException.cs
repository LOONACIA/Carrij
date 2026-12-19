namespace Carrij.Input;

/// <summary>단축키(키 입력 받기)나 붙여넣기(키 입력 보내기)에 필요한데 허용되지 않은 운영체제 권한 하나.</summary>
/// <param name="Id">표시 언어와 관계없이 권한을 구분하는 이름.</param>
/// <param name="Name">시스템 설정에 보이는 이름 (예: 입력 모니터링).</param>
/// <param name="Purpose">Carrij가 무엇에 쓰는지와 허용할 때 알아 둘 것.</param>
/// <param name="SettingsUri">그 권한의 시스템 설정 화면을 여는 주소.</param>
/// <param name="QuitsApp">허용하면 운영체제가 앱을 끄고 다시 연다 (macOS 입력 모니터링). 설정 창이 다시 열리지 않을 때 여는 곳을 알려 준다.</param>
public sealed record HotkeyPermission(string Id, string Name, string Purpose, string SettingsUri, bool QuitsApp = false);

/// <summary>운영체제 권한이 없어 키보드 훅을 켜지 못함 (macOS: 입력 모니터링 등). 메시지는 로그용 요약.</summary>
public sealed class HotkeyPermissionException(string message, IReadOnlyList<HotkeyPermission> missing) : InvalidOperationException(message)
{
    public IReadOnlyList<HotkeyPermission> Missing { get; } = missing;
}
