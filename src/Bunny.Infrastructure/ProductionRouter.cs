using System.Diagnostics;
using Bunny.Core;
namespace Bunny.Infrastructure;

public sealed record ProductionRoute(ProductionProvider Provider, ITranscriber Transcriber, IFormatter? Formatter);

// A session tries each configured provider once. An OpenAI formatter failure falls back
// using the original audio, never by mixing one provider's transcript with another pipeline.
public sealed class ProductionRouter : ITranscriber, IFormatter, IProviderRunDiagnostics
{
    private readonly ProductionRoute[] routes;
    private readonly string prompt;
    private readonly List<BackendAttempt> attempts = [];
    public event Action? Changed;
    public string? ActiveProvider { get; private set; }
    public string PreferredRoute => string.Join(" -> ", routes.Select(r => r.Provider));
    public IReadOnlyList<ProviderAttempt> Attempts => [];
    public IReadOnlyList<BackendAttempt> BackendAttempts => attempts.ToArray();
    public ProductionRouter(IEnumerable<ProductionRoute> routes, string prompt)
    {
        this.routes = routes.ToArray(); this.prompt = prompt;
        if (this.routes.Length == 0) throw new InvalidDataException("Add a Gemini or OpenAI API key in Bunny Settings before dictating.");
    }
    public static ProductionRouter Create(HttpClient http, BackendSettings settings, ApiCredentials keys, string prompt)
    {
        var routes = new List<ProductionRoute>();
        if (keys.GeminiApiKey.Length != 0) routes.Add(new(ProductionProvider.Gemini,
            new GeminiProvider(http, keys.GeminiApiKey, BackendSettings.CurrentGeminiTranscriber),
            new GeminiProvider(http, keys.GeminiApiKey, BackendSettings.CurrentGeminiTranscriber)));
        if (keys.OpenAIApiKey.Length != 0) routes.Add(new(ProductionProvider.OpenAI,
            new CompatibleTranscriber(http, new Uri("https://api.openai.com/v1/"), keys.OpenAIApiKey, "gpt-transcribe", "OpenAI"),
            new CompatibleFormatter(http, new Uri("https://api.openai.com/v1/"), keys.OpenAIApiKey, BackendSettings.CurrentOpenAIFormatter, "OpenAI")));
        return new ProductionRouter(routes.OrderBy(r => r.Provider == settings.PreferredProvider ? 0 : 1), prompt);
    }
    public async Task<ProviderResult> TranscribeAsync(string path, CancellationToken token)
    {
        ProviderException? last = null;
        foreach (var route in routes)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var transcript = await RunStage(route, "transcription", ct => route.Transcriber.TranscribeAsync(path, ct), 90, token).ConfigureAwait(false);
                ProviderResult result;
                if (route.Formatter is null)
                {
                    if (TranscriptContent.IsMissing(transcript.CombinedFormatting?.Text)) throw new NoTranscriptException();
                    result = transcript;
                }
                else
                {
                    if (TranscriptContent.IsMissing(transcript.Text)) throw new NoTranscriptException();
                    var formatted = await RunStage(route, "formatting", ct => route.Formatter.FormatAsync(transcript.Text, prompt, ct), 60, token).ConfigureAwait(false);
                    result = transcript with { CombinedFormatting = new CombinedFormatting(formatted.Text, prompt, "formatter-user-v11"),
                        PipelineFormatterResult = formatted };
                }
                return result;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (NoTranscriptException) { throw; }
            catch (ProviderException error) { last = error; }
            finally { Changed?.Invoke(); }
        }
        token.ThrowIfCancellationRequested();
        throw new ProviderException(last?.Kind ?? ProviderFailureKind.Unavailable,
            "All configured providers failed. Check your API keys, quota and provider availability in Settings.", last?.HttpStatusCode) { AllProvidersFailed = true };
    }
    private async Task<ProviderResult> RunStage(ProductionRoute route, string stage, Func<CancellationToken, Task<ProviderResult>> operation, int seconds, CancellationToken token)
    {
        ActiveProvider = $"{route.Provider} ? {(route.Formatter is null ? "Transcribing and formatting" : stage)}"; Changed?.Invoke();
        var started = DateTimeOffset.UtcNow; var timer = Stopwatch.StartNew();
        var outcome = AttemptOutcome.Failure; ProviderException? failure = null; ProviderResult? result = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
        try
        {
            result = await operation(timeout.Token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (timeout.IsCancellationRequested) throw new ProviderException(ProviderFailureKind.Timeout, "Provider timed out.");
            if (string.IsNullOrWhiteSpace(result.Text) || result.Text.Length > 60000 || result.Text.Contains('\0') || (stage == "formatting" && TranscriptContent.IsMissing(result.Text)))
                throw new ProviderException(ProviderFailureKind.InvalidResponse, "Provider returned invalid text.");
            outcome = AttemptOutcome.Success;
            return result with { ElapsedSeconds = timer.Elapsed.TotalSeconds };
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = AttemptOutcome.Cancelled; throw; }
        catch (OperationCanceledException) { failure = new(ProviderFailureKind.Timeout, "Provider timed out."); throw failure; }
        catch (ProviderException error) { failure = error; throw; }
        finally
        {
            attempts.Add(new((BackendTier)route.Provider, route.Provider.ToString(), route.Formatter is null ? "transcription-and-formatting" : stage, started, timer.Elapsed.TotalSeconds, outcome, failure?.Kind)
            { HttpStatusCode = failure?.HttpStatusCode, TotalTokens = result?.TotalTokens });
            Changed?.Invoke();
        }
    }
    public Task<ProviderResult> FormatAsync(string text, string prompt, CancellationToken token) => throw new InvalidOperationException("Production routes complete their own pipeline before delivery.");
}
