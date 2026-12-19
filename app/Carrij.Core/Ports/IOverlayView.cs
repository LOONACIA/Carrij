namespace Carrij;

public enum OverlayGlyph { Dot, Writing, Check }

/// <param name="Message">비어 있으면 문구 줄을 숨긴다.</param>
public sealed record OverlayLook(OverlayKind Kind, OverlayGlyph Glyph, bool Breathing,
    string Message, string? Detail, bool ShowLevel);

public interface IOverlayView
{
    /// <summary>상태를 그리고, 창이 보이지 않으면 띄운다.</summary>
    void Show(OverlayLook look);
    void SetDetail(string detail);
    void SetLevel(float level); // 0~1
    void Hide();
}
