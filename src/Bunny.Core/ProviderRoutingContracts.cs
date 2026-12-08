using System.Text.Json.Serialization;

namespace Bunny.Core;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BackendTier { Gemini, OpenAI }
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ProviderKind { Gemini, OpenAI }
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ProviderFailureKind { Authentication, RateLimit, Unavailable, Timeout, Network, InvalidResponse }
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AttemptOutcome { Success, Failure, Cancelled }

public sealed class ProviderException(ProviderFailureKind kind, string message, int? httpStatusCode = null) : IOException(message)
{
    public bool AllProvidersFailed { get; init; }
    public ProviderFailureKind Kind { get; } = kind;
    public int? HttpStatusCode { get; } = httpStatusCode;
}

public sealed record ProviderAttempt(ProviderKind Provider, string Stage, DateTimeOffset StartedUtc,
    double ElapsedSeconds, AttemptOutcome Outcome, ProviderFailureKind? Failure = null)
{
    public int? PromptTokens { get; init; }
    public int? CompletionTokens { get; init; }
    public int? TotalTokens { get; init; }
    public double? Neurons { get; init; }
}

public interface IProviderRunDiagnostics
{
    string PreferredRoute { get; }
    string? ActiveProvider { get; }
    IReadOnlyList<ProviderAttempt> Attempts { get; }
    IReadOnlyList<BackendAttempt> BackendAttempts => [];
}

public sealed record BackendAttempt(BackendTier Tier, string Backend, string Stage, DateTimeOffset StartedUtc,
    double ElapsedSeconds, AttemptOutcome Outcome, ProviderFailureKind? Failure = null)
{
    public int? HttpStatusCode { get; init; }
    public int? TotalTokens { get; init; }
    public double? Neurons { get; init; }
}
