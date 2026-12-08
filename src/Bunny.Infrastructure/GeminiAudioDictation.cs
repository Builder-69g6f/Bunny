using System.Text.Json;
using System.Text.RegularExpressions;
using Bunny.Core;

namespace Bunny.Infrastructure;

public sealed class GeminiAudioDictation(HttpClient client, string key, string model) : ITranscriber
{
    public const string PromptVersion = "gemini-audio-dictation-v6";
    public const string NoSpeech = "(No intelligible speech.)";
    private static readonly Lazy<string> prompt = new(() =>
    {
        using var stream = typeof(GeminiAudioDictation).Assembly.GetManifestResourceStream("Bunny.Infrastructure.Prompts.gemini-audio-dictation-v6.txt")
            ?? throw new IOException("Gemini dictation prompt is missing.");
        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
        return reader.ReadToEnd();
    });
    public static string Prompt => prompt.Value;

    public async Task<ProviderResult> TranscribeAsync(string audioPath, CancellationToken cancellationToken)
    {
        var response = await new GeminiProvider(client, key, model).GenerateDictationAsync(audioPath, Prompt, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var text = response.Text.Trim();
        if (text.Length > 60000 || text.Any(c => char.IsControl(c) && c is not '\r' and not '\n' and not '\t') ||
            text.Contains("<think>", StringComparison.OrdinalIgnoreCase) || text.Contains("</think>", StringComparison.OrdinalIgnoreCase)) throw Invalid();
        // Reject a stale multi-output contract rather than pasting its metadata.
        if (text.StartsWith('{'))
        {
            try
            {
                using var json = JsonDocument.Parse(text);
                if (json.RootElement.ValueKind == JsonValueKind.Object &&
                    (json.RootElement.TryGetProperty("transcript", out _) || json.RootElement.TryGetProperty("formatted_text", out _)) &&
                    (json.RootElement.TryGetProperty("status", out _) || json.RootElement.TryGetProperty("blocks", out _))) throw Invalid();
            }
            catch (JsonException) { }
        }
        if (text == NoSpeech) text = TranscriptContent.NoTranscript;
        else if (TranscriptContent.IsMissing(text)) throw Invalid();
        text = WithoutEmDashes(text).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        return response with
        {
            Text = text, FromCombinedRequest = true,
            CombinedFormatting = new CombinedFormatting(text, Prompt, PromptVersion)
        };
    }

    private static ProviderException Invalid() => new(ProviderFailureKind.InvalidResponse,
        "Gemini returned invalid formatted dictation.");

    private static string WithoutEmDashes(string text)
    {
        var listMarkers = Regex.Replace(text, @"(?m)^([ \t]*)\u2014[ \t]+", "$1- ");
        return Regex.Replace(listMarkers, @"[ \t]*\u2014[ \t]*", ", ");
    }
}