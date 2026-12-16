namespace Voxt.Input;

internal enum CaptureStep
{
    /// <summary>아직 입력 중 (누른 키가 남아 있음).</summary>
    Progress,
    /// <summary>눌렀던 키를 모두 뗐다. <see cref="HotkeyCapture.Combo"/>가 결과.</summary>
    Completed,
    /// <summary>Esc로 취소.</summary>
    Cancelled,
}

/// <param name="Swallow">true면 이 키 이벤트를 다른 앱과 Windows에 넘기지 않는다.</param>
internal readonly record struct CaptureResult(CaptureStep Step, bool Swallow);

/// <summary>
/// 설정 창에서 새 단축키를 입력받는다. 입력하는 동안 누른 키는 모두 가로채서
/// 시작 메뉴가 열리거나 다른 앱 단축키가 실행되지 않게 하고, 모든 키를 떼면 끝난다.
/// 키보드 훅 스레드에서 불린다.
/// </summary>
internal sealed class HotkeyCapture
{
    private const int VK_ESCAPE = 0x1B;

    /// <summary>한/영·한자 등 key up이 없을 수 있는 입력기 키. 기록하지 않고 그대로 통과시킨다.</summary>
    private static readonly HashSet<int> Ignored = [0x15, 0x16, 0x17, 0x18, 0x19, 0x1A, 0x1C, 0x1D, 0xE5, 0xE7, 0xFF];

    private readonly HashSet<int> _held = [];
    private readonly List<int> _combo = [];

    /// <summary>입력 중에 한 번이라도 누른 키 (누른 순서).</summary>
    public IReadOnlyList<int> Combo => _combo;

    public CaptureResult OnKey(int vk, bool isDown)
    {
        if (Ignored.Contains(vk)) return new(CaptureStep.Progress, false);
        if (isDown)
        {
            if (vk == VK_ESCAPE && _held.Count == 0) return new(CaptureStep.Cancelled, true);
            _held.Add(vk);
            if (!_combo.Contains(vk)) _combo.Add(vk);
            return new(CaptureStep.Progress, true);
        }
        // 입력을 시작하기 전에 누르고 있던 키(설정 창 버튼을 키보드로 누른 경우 등)의 up은 통과시킨다
        if (!_held.Remove(vk)) return new(CaptureStep.Progress, false);
        return new(_held.Count == 0 ? CaptureStep.Completed : CaptureStep.Progress, true);
    }
}
