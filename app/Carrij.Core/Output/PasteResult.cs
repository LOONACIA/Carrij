namespace Carrij.Output;

public enum PasteOutcome { Pasted, CopiedOnly, Failed }

public sealed record PasteResult(PasteOutcome Outcome, string Message);
