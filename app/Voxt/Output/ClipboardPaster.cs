using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;
using Voxt.Input;
using Voxt.Native;

namespace Voxt.Output;

internal enum PasteOutcome { Pasted, CopiedOnly, Failed }

internal sealed record PasteResult(PasteOutcome Outcome, string Message);

/// <summary>
/// 클립보드를 거쳐 지금 포커스된 창에 붙여넣는다.
/// 원래 클립보드(텍스트·이미지·파일 목록)를 백업했다가, 그사이 아무도 클립보드를 바꾸지 않았을 때만 되돌린다.
/// 넣는 텍스트는 Win+V 기록과 클라우드 동기화에서 제외한다. UI 스레드에서 쓴다.
/// </summary>
internal sealed class ClipboardPaster : IDisposable
{
    private const int OpenRetries = 10;
    private const int OpenRetryDelayMs = 20;
    // 8K 화면 캡처(DIB 약 130MB)도 담기게. 이보다 크면 백업하지 못해 붙여넣은 뒤 그 내용을 잃는다 (로그에 남김)
    private const int MaxFormatBytes = 256 * 1024 * 1024;
    private static readonly int[] Modifiers = [0x10, 0x11, 0x12, 0x5B, 0x5C]; // Shift, Ctrl, Alt, LWin, RWin

    private static readonly uint FmtExcludeFromMonitor = Win32.RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    private static readonly uint FmtCanIncludeInHistory = Win32.RegisterClipboardFormat("CanIncludeInClipboardHistory");
    private static readonly uint FmtCanUploadToCloud = Win32.RegisterClipboardFormat("CanUploadToCloudClipboard");
    private static readonly uint FmtDropEffect = Win32.RegisterClipboardFormat("Preferred DropEffect");

    // EmptyClipboard가 소유자를 정하려면 창 핸들이 필요하다 → 메시지 전용 창
    private readonly HwndSource _owner = new(new HwndSourceParameters("voxt-clipboard")
    {
        ParentWindow = new IntPtr(-3), // HWND_MESSAGE
        WindowStyle = 0,
        Width = 0,
        Height = 0,
    });

    private IntPtr Owner => _owner.Handle;

    public async Task<PasteResult> PasteAsync(string text, PasteSettings settings)
    {
        if (!settings.AutoPaste) return CopyOnly(text, "클립보드에 복사함");

        // 보조키가 눌린 채 Ctrl+V를 보내면 다른 단축키가 된다
        if (!await WaitForModifiersReleasedAsync(settings.ModifierReleaseTimeoutMs))
            return CopyOnly(text, "키가 눌려 있어 클립보드에 복사함");

        IntPtr target = Win32.GetForegroundWindow();
        if (target == 0) return CopyOnly(text, "입력할 창이 없어 클립보드에 복사함");
        if (IntegrityLevel.IsHigherThanSelf(target))
            return CopyOnly(text, "관리자 권한 창이라 클립보드에 복사함 (Ctrl+V로 붙여넣기)");

        Snapshot? backup = settings.RestoreClipboard ? Snapshot.Capture(this) : null;
        if (settings.RestoreClipboard && backup is null) Log.Warn("클립보드를 열지 못해 원래 내용을 백업하지 못했습니다");
        if (!TrySetText(text, out uint sequence))
            return new PasteResult(PasteOutcome.Failed, "클립보드를 열 수 없습니다");
        if (!InputInjector.SendCtrlV())
            return new PasteResult(PasteOutcome.CopiedOnly, "붙여넣기 입력이 막혀 클립보드에 복사함");

        if (backup is not null)
        {
            await Task.Delay(settings.RestoreDelayMs);
            backup.RestoreIfUnchanged(this, sequence);
        }
        return new PasteResult(PasteOutcome.Pasted, "붙여넣음");
    }

    /// <summary>붙여넣지 않고 클립보드에만 넣는다.</summary>
    public PasteResult CopyOnly(string text, string message) =>
        TrySetText(text, out _)
            ? new PasteResult(PasteOutcome.CopiedOnly, message)
            : new PasteResult(PasteOutcome.Failed, "클립보드를 열 수 없습니다");

    private static async Task<bool> WaitForModifiersReleasedAsync(int timeoutMs)
    {
        long deadline = Environment.TickCount64 + timeoutMs;
        while (true)
        {
            if (!Modifiers.Any(KeyboardHook.IsPhysicallyDown)) return true;
            if (Environment.TickCount64 > deadline) return false;
            await Task.Delay(15);
        }
    }

    private bool TrySetText(string text, out uint sequence)
    {
        sequence = 0;
        if (!Open()) return false;
        try
        {
            Win32.EmptyClipboard();
            if (!SetData(Win32.CF_UNICODETEXT, Encoding.Unicode.GetBytes(text + "\0"))) return false;
            SetPrivacyFormats();
        }
        finally
        {
            Win32.CloseClipboard();
        }
        sequence = Win32.GetClipboardSequenceNumber();
        return true;
    }

    /// <summary>Win+V 기록, 클라우드 클립보드, 클립보드 감시 프로그램에서 제외.</summary>
    private static void SetPrivacyFormats()
    {
        var zero = BitConverter.GetBytes(0u);
        SetData(FmtExcludeFromMonitor, zero);
        SetData(FmtCanIncludeInHistory, zero);
        SetData(FmtCanUploadToCloud, zero);
    }

    private bool Open()
    {
        for (int i = 0; i < OpenRetries; i++)
        {
            if (Win32.OpenClipboard(Owner)) return true;
            Thread.Sleep(OpenRetryDelayMs);
        }
        Log.Warn("클립보드를 열지 못함 (다른 프로그램이 사용 중)");
        return false;
    }

    private static bool SetData(uint format, byte[] data)
    {
        IntPtr h = Win32.GlobalAlloc(Win32.GMEM_MOVEABLE, (nuint)Math.Max(data.Length, 1));
        if (h == 0) return false;
        IntPtr p = Win32.GlobalLock(h);
        if (p == 0)
        {
            Win32.GlobalFree(h);
            return false;
        }
        Marshal.Copy(data, 0, p, data.Length);
        Win32.GlobalUnlock(h);
        if (Win32.SetClipboardData(format, h) == 0)
        {
            Win32.GlobalFree(h);
            return false;
        }
        return true; // 성공하면 메모리는 시스템 소유
    }

    private static byte[]? ReadData(uint format)
    {
        IntPtr h = Win32.GetClipboardData(format);
        if (h == 0) return null;
        long size = (long)Win32.GlobalSize(h);
        if (size <= 0 || size > MaxFormatBytes) return null;
        IntPtr p = Win32.GlobalLock(h);
        if (p == 0) return null;
        try
        {
            var data = new byte[size];
            Marshal.Copy(p, data, 0, (int)size);
            return data;
        }
        finally
        {
            Win32.GlobalUnlock(h);
        }
    }

    private sealed class Snapshot
    {
        private readonly List<(uint Format, byte[] Data)> _items = [];

        public static Snapshot? Capture(ClipboardPaster paster)
        {
            if (!paster.Open()) return null;
            var snapshot = new Snapshot();
            try
            {
                // 이미지는 하나만 백업하면 나머지 형식은 Windows가 만들어 준다
                uint image = Win32.IsClipboardFormatAvailable(Win32.CF_DIBV5) ? Win32.CF_DIBV5 : Win32.CF_DIB;
                foreach (var format in new[] { Win32.CF_UNICODETEXT, image, Win32.CF_HDROP, FmtDropEffect })
                {
                    if (!Win32.IsClipboardFormatAvailable(format)) continue;
                    if (ReadData(format) is { } data) snapshot._items.Add((format, data));
                    else Log.Warn($"클립보드 형식 {format}을 백업하지 못해(너무 크거나 읽을 수 없음) 붙여넣은 뒤 되돌리지 못합니다");
                }
            }
            finally
            {
                Win32.CloseClipboard();
            }
            return snapshot;
        }

        /// <summary>우리가 넣은 뒤로 클립보드가 바뀌지 않았을 때만, 한 번의 잠금 안에서 확인하고 되돌린다.</summary>
        public void RestoreIfUnchanged(ClipboardPaster paster, uint expectedSequence)
        {
            if (!paster.Open()) return;
            try
            {
                if (Win32.GetClipboardSequenceNumber() != expectedSequence)
                {
                    Log.Info("붙여넣기 후 클립보드가 바뀌어 원래 내용을 되돌리지 않음");
                    return;
                }
                Win32.EmptyClipboard();
                foreach (var (format, data) in _items) SetData(format, data);
                // 되돌린 내용이 Win+V 기록에 중복으로 쌓이지 않게
                if (_items.Count > 0) SetPrivacyFormats();
            }
            finally
            {
                Win32.CloseClipboard();
            }
        }
    }

    public void Dispose() => _owner.Dispose();
}
