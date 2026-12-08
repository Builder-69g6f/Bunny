namespace Bunny.Core;
public sealed record BackendSettings
{
    public const string CurrentOpenAIFormatter = "gpt-6-luna";
    public const string CurrentGeminiTranscriber = "gemini-3.5-flash-lite";
    public ProductionProvider PreferredProvider { get; init; } = ProductionProvider.Gemini;
    public void Validate()
    {
        if (!Enum.IsDefined(PreferredProvider)) throw new InvalidDataException("Choose Gemini or OpenAI.");
    }
}
