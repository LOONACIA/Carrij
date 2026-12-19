using Carrij.Output;

namespace Carrij;

/// <summary>받아쓴 글을 설정에 따라 클립보드에 복사하거나 현재 창에 붙여 넣는다.</summary>
public interface ITextOutput
{
    Task<PasteResult> PasteAsync(string text, PasteSettings settings);
}
