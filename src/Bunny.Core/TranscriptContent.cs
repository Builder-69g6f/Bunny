namespace Bunny.Core;

public static class TranscriptContent
{
    public const string NoTranscript = "(No transcript provided.)";
    public static bool IsMissing(string? text) => string.IsNullOrWhiteSpace(text) || text.Trim() == NoTranscript || text?.Trim() == "(No intelligible speech.)";
}

public sealed class NoTranscriptException() : IOException(TranscriptContent.NoTranscript);
