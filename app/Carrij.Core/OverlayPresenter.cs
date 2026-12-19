namespace Carrij;

/// <summary>UI 스레드에서 오버레이 모양과 숨길 시점을 정한다.</summary>
public sealed class OverlayPresenter(IOverlayView view, IUiDispatcher dispatcher, TimeProvider? time = null)
    : IOverlay, IDisposable
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private ITimer? _hideTimer;
    private long _generation;
    private bool _showLevel;

    /// <param name="autoHide">null이면 다음 상태가 올 때까지 계속 보인다.</param>
    public void ShowStatus(OverlayKind kind, string message, string? detail = null, TimeSpan? autoHide = null)
    {
        CancelHide();
        bool pictureOnly = string.IsNullOrEmpty(message);
        var glyph = kind switch
        {
            OverlayKind.Working when pictureOnly => OverlayGlyph.Writing,
            OverlayKind.Success when pictureOnly => OverlayGlyph.Check,
            _ => OverlayGlyph.Dot,
        };
        bool recording = kind == OverlayKind.Recording;
        var look = new OverlayLook(kind, glyph, recording, message, detail, ShowLevel: recording);
        _showLevel = look.ShowLevel;
        view.Show(look);

        if (autoHide is { } delay)
        {
            long generation = _generation;
            _hideTimer = _time.CreateTimer(_ => dispatcher.Post(() =>
            {
                // 타이머를 멈추기 전에 UI 큐에 들어온 작업일 수 있다.
                if (generation == _generation) HideNow();
            }), null, delay, Timeout.InfiniteTimeSpan);
        }
    }

    public void SetDetail(string detail) => view.SetDetail(detail);

    public void SetLevel(float level)
    {
        if (_showLevel) view.SetLevel(level);
    }

    public void HideNow()
    {
        CancelHide();
        _showLevel = false;
        view.Hide();
    }

    private void CancelHide()
    {
        _generation++;
        _hideTimer?.Dispose();
        _hideTimer = null;
    }

    public void Dispose() => CancelHide();
}
