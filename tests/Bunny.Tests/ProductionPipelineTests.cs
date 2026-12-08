using System.Net;
using System.Text;
using System.Text.Json;
using Bunny.Core;
using Bunny.Infrastructure;

namespace Bunny.Tests;

internal static class ProductionPipelineTests
{
    public static IEnumerable<(string Name, Func<Task> Run)> All()
    {
        yield return ("Separate pipeline saves transcript, final output and usage", () => WithFolder(CloudSuccess));
        yield return ("Formatting failure retains raw transcript without delivery", () => WithFolder(FormatFailure));
        yield return ("Direct delivery does not claim clipboard use", () => WithFolder(DirectSuccess));
        yield return ("Transcription failure retains recording without delivery", () => WithFolder(TranscribeFailure));
        yield return ("Cancelling transcription waits and removes owned session", () => WithFolder(root => CancelProvider(root, false)));
        yield return ("Cancelling formatting waits and removes owned session", () => WithFolder(root => CancelProvider(root, true)));
        yield return ("Cancelling before delivery prevents insertion", () => WithFolder(CancelDelivery));
        yield return ("Committed delivery survives late cancellation", () => WithFolder(CommittedDelivery));
        yield return ("Session artifacts cannot be overwritten", () => WithFolder(ArtifactOverwrite));
    }

    private static async Task CloudSuccess(string root)
    {
        var providers = new Providers();
        var delivery = new Delivery();
        var pipeline = Pipeline(root, providers, delivery);
        await new SessionCoordinator().RunAsync(pipeline);
        Check(delivery.Count == 1 && delivery.Text == "Clean text.", "Wrong delivery.");
        Check(File.ReadAllText(Path.Combine(pipeline.DirectoryPath!, "transcript.txt")) == "raw uhh text", "Raw transcript modified.");
        Check(File.ReadAllText(Path.Combine(pipeline.DirectoryPath!, "formatter-prompt.txt")) == "Exact prompt\n", "Prompt changed.");
        using var metadata = JsonDocument.Parse(File.ReadAllText(Path.Combine(pipeline.DirectoryPath!, "metadata.json")));
        Check(metadata.RootElement.GetProperty("Status").GetString() == "clipboard-only", "Wrong final status.");
        Check(metadata.RootElement.GetProperty("FormatterResult").GetProperty("TotalTokens").GetInt32() == 9, "Usage not saved.");
    }

    private static async Task FormatFailure(string root)
    {
        var providers = new Providers { FailureAt = "format" };
        var delivery = new Delivery();
        var pipeline = Pipeline(root, providers, delivery);
        await Fails<IOException>(() => new SessionCoordinator().RunAsync(pipeline));
        Check(delivery.Count == 0 && File.Exists(Path.Combine(pipeline.DirectoryPath!, "transcript.txt")), "Lost transcript or delivered failure.");
        Check(!File.Exists(Path.Combine(pipeline.DirectoryPath!, "formatted.txt")), "Invented formatted file.");
    }

    private static async Task DirectSuccess(string root)
    {
        var delivery = new Delivery { DirectOnly = true };
        var pipeline = Pipeline(root, new Providers(), delivery);
        await new SessionCoordinator().RunAsync(pipeline);
        using var metadata = JsonDocument.Parse(File.ReadAllText(Path.Combine(pipeline.DirectoryPath!, "metadata.json")));
        Check(metadata.RootElement.GetProperty("Status").GetString() == "pasted" &&
            metadata.RootElement.GetProperty("Error").ValueKind == JsonValueKind.Null &&
            !metadata.RootElement.GetProperty("Delivery").GetProperty("Copied").GetBoolean(), "Direct insertion was falsely recorded as a clipboard error.");
    }

    private static async Task TranscribeFailure(string root)
    {
        var delivery = new Delivery();
        var pipeline = Pipeline(root, new Providers { FailureAt = "transcribe" }, delivery);
        await Fails<IOException>(() => new SessionCoordinator().RunAsync(pipeline));
        Check(delivery.Count == 0 && File.Exists(Path.Combine(pipeline.DirectoryPath!, "audio.wav")), "Audio lost or failed delivery.");
        using var metadata = JsonDocument.Parse(File.ReadAllText(Path.Combine(pipeline.DirectoryPath!, "metadata.json")));
        Check(metadata.RootElement.GetProperty("AudioUploadAttempted").GetBoolean() && !metadata.RootElement.GetProperty("AudioUploaded").GetBoolean(), "Upload status dishonest.");
    }

    private static async Task CancelProvider(string root, bool formatting)
    {
        var providers = new Providers { PauseAt = formatting ? "format" : "transcribe" };
        var delivery = new Delivery();
        var pipeline = Pipeline(root, providers, delivery);
        var coordinator = new SessionCoordinator();
        var running = coordinator.RunAsync(pipeline);
        await providers.Started.Task;
        var cancelled = coordinator.CancelAsync();
        Check(!cancelled.IsCompleted, "Cancellation released session before provider finished.");
        providers.Release.SetResult();
        await Task.WhenAll(running, cancelled);
        Check(!Directory.Exists(pipeline.DirectoryPath) && delivery.Count == 0, "Late files or delivery after cancel.");
    }

    private static async Task CancelDelivery(string root)
    {
        var delivery = new Delivery { PauseBeforeCommit = true };
        var pipeline = Pipeline(root, new Providers(), delivery);
        var coordinator = new SessionCoordinator();
        var running = coordinator.RunAsync(pipeline);
        await delivery.Started.Task;
        var cancelled = coordinator.CancelAsync();
        delivery.Release.SetResult();
        await Task.WhenAll(cancelled, running);
        Check(delivery.Count == 0 && !Directory.Exists(pipeline.DirectoryPath), "Late delivery committed.");
    }

    private static async Task CommittedDelivery(string root)
    {
        var delivery = new Delivery { PauseAfterCommit = true };
        var pipeline = Pipeline(root, new Providers(), delivery);
        var coordinator = new SessionCoordinator();
        var running = coordinator.RunAsync(pipeline);
        await delivery.Committed.Task;
        var cancelled = coordinator.CancelAsync();
        delivery.Release.SetResult();
        await Task.WhenAll(cancelled, running);
        Check(delivery.Count == 1 && Directory.Exists(pipeline.DirectoryPath), "Delivered session was deleted.");
    }

    private static Task ArtifactOverwrite(string root)
    {
        var folder = SessionFolder.Create(root, Guid.NewGuid(), DateTimeOffset.UtcNow);
        folder.WriteText("transcript.txt", "original");
        Throws<IOException>(() => folder.WriteText("transcript.txt", "replacement"));
        Check(File.ReadAllText(Path.Combine(folder.DirectoryPath, "transcript.txt")) == "original", "Artifact overwritten.");
        return Task.CompletedTask;
    }

    private static AudioSessionPipeline Pipeline(string root, Providers providers, Delivery delivery) => new(
        new AppSettings { SessionsRoot = root, SaveSessionHistory = true }, new Recorder(), false,
        cloud: new CloudSessionServices(providers, providers, "Exact prompt\n", "test-v3", delivery));

    private sealed class Recorder : IAudioRecorder
    {
        public Task<AudioRecordingResult> RecordAsync(string path, RecordingRequest request, Task finish,
            IProgress<RecordingMeter>? meter, CancellationToken cancellationToken)
        {
            WriteAudio(path);
            return Task.FromResult(new AudioRecordingResult(TimeSpan.FromMilliseconds(1), 32, 0.5, "Synthetic", "user"));
        }
    }

    private sealed class Providers : ITranscriber, IFormatter
    {
        public string? FailureAt { get; init; }
        public string? PauseAt { get; init; }
        public TaskCompletionSource Started { get; } = Signal();
        public TaskCompletionSource Release { get; } = Signal();
        public Task<ProviderResult> TranscribeAsync(string path, CancellationToken token) => Run("transcribe", "raw uhh text");
        public Task<ProviderResult> FormatAsync(string text, string prompt, CancellationToken token) => Run("format", "Clean text.");
        private async Task<ProviderResult> Run(string stage, string text)
        {
            if (PauseAt == stage) { Started.SetResult(); await Release.Task; }
            if (FailureAt == stage) throw new IOException("Test provider failed.");
            return new ProviderResult(text, "Fake", stage) { TotalTokens = 9, ElapsedSeconds = 0.1, ResponseJson = "{}" };
        }
    }

    private sealed class Delivery : ITextDelivery
    {
        public bool DirectOnly { get; init; }
        public bool PauseBeforeCommit { get; init; }
        public bool PauseAfterCommit { get; init; }
        public int Count { get; private set; }
        public string? Text { get; private set; }
        public TaskCompletionSource Started { get; } = Signal();
        public TaskCompletionSource Committed { get; } = Signal();
        public TaskCompletionSource Release { get; } = Signal();
        public async Task<DeliveryResult> DeliverAsync(string text, SessionContext context)
        {
            Started.SetResult();
            if (PauseBeforeCommit) await Release.Task;
            if (!context.TryComplete(() => { Count++; Text = text; })) throw new OperationCanceledException(context.CancellationToken);
            Committed.SetResult();
            if (PauseAfterCommit) await Release.Task;
            return DirectOnly ? new DeliveryResult(true, "Synthetic direct insertion") { Copied = false }
                : new DeliveryResult(false, "Synthetic clipboard");
        }
    }

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => respond(request, cancellationToken);
    }
    private static HttpClient Client(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) => new(new Handler(respond));
    private static HttpResponseMessage Response(string text, HttpStatusCode status = HttpStatusCode.OK) => new(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
    private static string GroqResponse(string text, string finish = "stop") => JsonSerializer.Serialize(new
    {
        choices = new[] { new { message = new { content = text }, finish_reason = finish } }, usage = new { prompt_tokens = 5, completion_tokens = 4, total_tokens = 9 }
    });
    private static void WriteAudio(string path)
    {
        using var wave = new PcmWaveFile(path);
        wave.Write(new byte[] { 0, 64, 0, 32 });
    }
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }
    private static async Task<T> Fails<T>(Func<Task> action) where T : Exception
    {
        try { await action(); } catch (T error) { return error; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }
    private static async Task WithFolder(Func<string, Task> action)
    {
        var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "test-data"));
        var root = Path.Combine(parent, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try { await action(root); }
        finally
        {
            if (Path.GetDirectoryName(Path.GetFullPath(root)) != parent) throw new Exception("Unsafe test cleanup path.");
            Directory.Delete(root, true);
        }
    }
}
