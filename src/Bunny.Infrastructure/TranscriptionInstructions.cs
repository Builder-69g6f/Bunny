namespace Bunny.Infrastructure;
public static class TranscriptionInstructions
{
    public const string Version = "transcription-verbatim-v2";
    private static readonly Lazy<string> text = new(() =>
    {
        using var stream = typeof(TranscriptionInstructions).Assembly.GetManifestResourceStream("Bunny.Infrastructure.Prompts.transcription-verbatim-v2.txt") ?? throw new IOException("Transcription prompt is missing.");
        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
        return reader.ReadToEnd();
    });
    public static string Prompt => text.Value;
}
