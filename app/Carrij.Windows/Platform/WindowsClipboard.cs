using Carrij.Output;
using Carrij.Presentation;

namespace Carrij.Platform;

/// <summary>설정 창의 복사 (명령 복사 등). 붙여넣기와 같은 Win32 클립보드 코드를 쓴다 (UI 스레드).</summary>
internal sealed class WindowsClipboard(ClipboardPaster paster) : IClipboard
{
    public bool TrySetText(string text) => paster.TryCopy(text);
}
