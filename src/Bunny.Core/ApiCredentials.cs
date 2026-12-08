namespace Bunny.Core;
public sealed class ApiCredentials
{
    public string OpenAIApiKey { get; init; } = "";
    public string GeminiApiKey { get; init; } = "";
    public void Validate()
    {
        if (OpenAIApiKey.Length == 0 && GeminiApiKey.Length == 0) throw new InvalidDataException("Enter a Gemini or OpenAI API key.");
        foreach (var secret in new[] { OpenAIApiKey, GeminiApiKey })
            if (secret.Length > 4096 || secret.Any(char.IsWhiteSpace) || secret.Any(char.IsControl)) throw new InvalidDataException("API keys cannot contain spaces or control characters.");
    }
    public override string ToString() => "API credentials (redacted)";
}
