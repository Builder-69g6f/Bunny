namespace Bunny.Core;

public sealed record ProviderResult(string Text, string Provider, string Model)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public CombinedFormatting? CombinedFormatting { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public ProviderResult? PipelineFormatterResult { get; init; }
    public bool FromCombinedRequest { get; init; }
    public double ElapsedSeconds { get; init; }
    public int? PromptTokens { get; init; }
    public int? CompletionTokens { get; init; }
    public int? TotalTokens { get; init; }
    public double? Neurons { get; init; }
    public string? RequestId { get; init; }
    public string? ResponseJson { get; init; }
}

public sealed record CombinedFormatting(string Text, string Prompt, string PromptVersion);

public sealed record DeliveryResult(bool Pasted, string Reason)
{
    public bool Copied { get; init; } = true;
    public string? Method { get; init; }
    public string? ClipboardCleanup { get; init; }
}

public interface ITextDelivery
{
    Task<DeliveryResult> DeliverAsync(string text, SessionContext context);
}

public sealed record CloudSessionServices(ITranscriber Transcriber, IFormatter Formatter,
    string Prompt, string PromptVersion, ITextDelivery Delivery)
{
    public IProviderRunDiagnostics? Routing { get; init; }
}

public interface ITranscriber
{
    Task<ProviderResult> TranscribeAsync(string audioPath, CancellationToken cancellationToken);
}

public interface IFormatter
{
    Task<ProviderResult> FormatAsync(string transcript, string prompt, CancellationToken cancellationToken);
}
