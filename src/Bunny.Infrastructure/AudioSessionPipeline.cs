using System.Security.Cryptography;
using Bunny.Core;

namespace Bunny.Infrastructure;

public sealed record AudioSessionMetadata
{
    public int SchemaVersion { get; init; } = 1;
    public Guid SessionId { get; init; }
    public DateTimeOffset StartedUtc { get; init; }
    public DateTimeOffset? FinishedUtc { get; init; }
    public string Status { get; init; } = "recording";
    public string Trigger { get; init; } = "toggle";
    public string? RequestedMicrophoneId { get; init; }
    public string? MicrophoneName { get; init; }
    public string AudioFile { get; init; } = "audio.wav";
    public int SampleRate { get; init; } = 16000;
    public int Channels { get; init; } = 1;
    public int BitsPerSample { get; init; } = 16;
    public long DataBytes { get; init; }
    public double DurationSeconds { get; init; }
    public double Peak { get; init; }
    public bool HasSignal { get; init; }
    public string? StopReason { get; init; }
    public string? AudioSha256 { get; init; }
    public string? Error { get; init; }
    public bool AudioUploaded { get; init; }
    public bool AudioUploadAttempted { get; init; }
    public string? PromptVersion { get; init; }
    public string? PromptSha256 { get; init; }
    public string PromptFile { get; init; } = "formatter-prompt.txt";
    public string ProcessingMode { get; init; } = "separate";
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProviderResult? DictationResult { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProviderResult? TranscriberResult { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProviderResult? FormatterResult { get; init; }
    public DeliveryResult? Delivery { get; init; }
    public string? PreferredRoute { get; init; }
    public IReadOnlyList<ProviderAttempt> ProviderAttempts { get; init; } = [];
    public IReadOnlyList<BackendAttempt> BackendAttempts { get; init; } = [];
    public string Transcription { get; init; } = "not implemented; preview only";
    public string Formatting { get; init; } = "not implemented; preview only";
}

public sealed class AudioSessionPipeline : ISessionPipeline
{
    private readonly AppSettings settings;
    private readonly IAudioRecorder recorder;
    private readonly IProgress<RecordingMeter>? meter;
    private readonly TaskCompletionSource finish = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TimeSpan previewDelay;
    private readonly string workingRoot;
    private SessionFolder? folder;
    private AudioSessionMetadata? metadata;
    private readonly CloudSessionServices? cloud;
    private ProviderResult? transcription;
    private ProviderResult? formatting;
    public DeliveryResult? Delivery { get; private set; }

    public AudioSessionPipeline(AppSettings settings, IAudioRecorder recorder, bool holdMode,
        IProgress<RecordingMeter>? meter = null, TimeSpan? previewDelay = null, CloudSessionServices? cloud = null, string? workingRoot = null)
    {
        settings.Validate();
        ArgumentNullException.ThrowIfNull(recorder);
        this.settings = settings;
        this.recorder = recorder;
        this.meter = meter;
        this.previewDelay = previewDelay ?? TimeSpan.FromMilliseconds(1500);
        this.cloud = cloud;
        this.workingRoot = workingRoot ?? ProductionIdentity.WorkingRoot;
        HoldMode = holdMode;
    }

    public bool HoldMode { get; }
    public string? DirectoryPath => folder?.DirectoryPath;
    public void Finish() => finish.TrySetResult();

    public async Task RecordAsync(SessionContext context)
    {
        try
        {
            await Task.Run(() =>
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                var started = DateTimeOffset.UtcNow;
                folder = SessionFolder.Allocate(settings.SaveSessionHistory ? settings.SessionsRoot : workingRoot, context.Id, started);
                folder.Initialize();
                metadata = new AudioSessionMetadata
                {
                    SessionId = context.Id, StartedUtc = started,
                    Trigger = HoldMode ? "hold" : "toggle-or-ui",
                    RequestedMicrophoneId = settings.MicrophoneId,
                    Transcription = cloud is null ? "not implemented; preview only" : "pending",
                    Formatting = cloud is null ? "not implemented; preview only" : "pending"
                };
                WriteMetadata();
            }).ConfigureAwait(false);
            context.CancellationToken.ThrowIfCancellationRequested();
            var result = await recorder.RecordAsync(folder!.AudioPath,
                new RecordingRequest(settings.MicrophoneId, TimeSpan.FromMinutes(5)), finish.Task,
                meter, context.CancellationToken).ConfigureAwait(false);
            context.CancellationToken.ThrowIfCancellationRequested();
            metadata = metadata! with
            {
                Status = "recorded", DataBytes = result.DataBytes, DurationSeconds = result.Duration.TotalSeconds,
                Peak = result.Peak, HasSignal = result.HasSignal, MicrophoneName = result.DeviceName,
                StopReason = result.StopReason
            };
            await Task.Run(() =>
            {
                using var audio = File.OpenRead(folder.AudioPath);
                metadata = metadata with { AudioSha256 = Convert.ToHexString(SHA256.HashData(audio)).ToLowerInvariant() };
                Commit(context);
            }).ConfigureAwait(false);
            if (result.DataBytes == 0)
                throw new InvalidDataException("No audio was recorded. Check the selected microphone and Windows microphone access.");
            if (!result.HasSignal)
                throw new InvalidDataException("The recording was silent or nearly silent. Check the microphone, mute and input level. The audio was kept for inspection.");
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            await MarkFailureAsync(context, error).ConfigureAwait(false);
            throw;
        }
    }

    public Task TranscribeAsync(SessionContext context) => cloud is null
        ? PreviewAsync(context, "transcription-preview") : TranscribeCloudAsync(context);
    public Task FormatAsync(SessionContext context) => cloud is null
        ? PreviewAsync(context, "formatting-preview") : FormatCloudAsync(context);

    private async Task TranscribeCloudAsync(SessionContext context)
    {
        try
        {
            await Task.Run(() => Guard(context, () =>
            {
                metadata = metadata! with
                {
                    Status = "transcribing", AudioUploadAttempted = true, PromptVersion = cloud!.PromptVersion,
                    PromptSha256 = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(cloud.Prompt))).ToLowerInvariant(),
                    Transcription = "pending", Formatting = "pending"
                };
                WriteMetadata();
            })).ConfigureAwait(false);
            transcription = cloud!.Routing is null
                ? await TimedAsync(token => cloud.Transcriber.TranscribeAsync(folder!.AudioPath, token), TimeSpan.FromSeconds(90), context).ConfigureAwait(false)
                : await cloud.Transcriber.TranscribeAsync(folder!.AudioPath, context.CancellationToken).ConfigureAwait(false);
            await Task.Run(() => Guard(context, () =>
            {
                if (!transcription.FromCombinedRequest) folder!.WriteText("transcript.txt", transcription.Text);
                if (transcription.Provider == "Gemini" && !transcription.FromCombinedRequest) folder!.WriteText("transcription-prompt.txt", TranscriptionInstructions.Prompt);
                if (transcription.ResponseJson is { } response) folder!.WriteText(!transcription.FromCombinedRequest ? "transcriber-response.json" : "dictation-response.json", response);
                if (transcription.FromCombinedRequest && transcription.CombinedFormatting is { } combined)
                {
                    folder!.WriteText("dictation-prompt.txt", combined.Prompt);
                    metadata = metadata! with
                    {
                        ProcessingMode = "audio-to-formatted-text", PromptFile = "dictation-prompt.txt", PromptVersion = combined.PromptVersion,
                        PromptSha256 = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(combined.Prompt))).ToLowerInvariant()
                    };
                }
                metadata = metadata! with
                {
                    Status = "transcribed", AudioUploaded = true, Transcription = "complete",
                    DictationResult = !transcription.FromCombinedRequest ? null : transcription with { ResponseJson = null },
                    TranscriberResult = !transcription.FromCombinedRequest ? transcription with { ResponseJson = null } : null
                };
                WriteMetadata();
            })).ConfigureAwait(false);
        }
        catch (Exception error) { await FailCloudAsync(context, error).ConfigureAwait(false); throw; }
    }

    private async Task FormatCloudAsync(SessionContext context)
    {
        try
        {
            if (TranscriptContent.IsMissing(transcription?.Text)) throw new NoTranscriptException();
            metadata = metadata! with { Status = "formatting" };
            await Task.Run(() => Guard(context, () =>
            {
                if (transcription?.FromCombinedRequest != true) folder!.WriteText("formatter-prompt.txt", cloud!.Prompt);
                WriteMetadata();
            })).ConfigureAwait(false);
            formatting = transcription?.CombinedFormatting is { } combined
                ? transcription.PipelineFormatterResult ?? new ProviderResult(combined.Text, transcription.Provider, transcription.Model) { FromCombinedRequest = true }
                : cloud!.Routing is null
                ? await TimedAsync(token => cloud.Formatter.FormatAsync(transcription!.Text, cloud.Prompt, token), TimeSpan.FromSeconds(60), context).ConfigureAwait(false)
                : await cloud.Formatter.FormatAsync(transcription!.Text, cloud.Prompt, context.CancellationToken).ConfigureAwait(false);
            if (TranscriptContent.IsMissing(formatting.Text))
                throw new ProviderException(ProviderFailureKind.InvalidResponse, "The formatter incorrectly reported missing content for a supplied transcript.");
            formatting = formatting with { Text = OutputLayout.Normalize(formatting.Text) };
            await Task.Run(() => Guard(context, () =>
            {
                folder!.WriteText("formatted.txt", formatting.Text);
                if (formatting.ResponseJson is { } response) folder.WriteText("formatter-response.json", response);
                metadata = metadata! with
                {
                    Status = "ready-to-deliver", Formatting = "complete",
                    FormatterResult = transcription?.FromCombinedRequest != true ? formatting with { ResponseJson = null } : null
                };
                WriteMetadata();
            })).ConfigureAwait(false);
        }
        catch (Exception error) { await FailCloudAsync(context, error).ConfigureAwait(false); throw; }
    }

    public async Task DeliverAsync(SessionContext context)
    {
        if (cloud is null)
        {
            if (!context.TryComplete(() => Deliver(context))) throw new OperationCanceledException(context.CancellationToken);
            return;
        }
        try
        {
            if (TranscriptContent.IsMissing(formatting?.Text)) throw new NoTranscriptException();
            Delivery = await cloud.Delivery.DeliverAsync(formatting!.Text, context).ConfigureAwait(false);
            metadata = metadata! with
            {
                Status = Delivery.Pasted ? "pasted" : Delivery.Copied ? "clipboard-only" : "delivery-failed",
                Delivery = Delivery, Error = Delivery.Pasted || Delivery.Copied ? null : Delivery.Reason, FinishedUtc = DateTimeOffset.UtcNow
            };
            await Task.Run(WriteMetadata).ConfigureAwait(false);
        }
        catch (Exception error) { await FailCloudAsync(context, error).ConfigureAwait(false); throw; }
    }

    private Task FailCloudAsync(SessionContext context, Exception error)
    {
        context.CancellationToken.ThrowIfCancellationRequested();
        return MarkFailureAsync(context, error);
    }

    private static async Task<ProviderResult> TimedAsync(Func<CancellationToken, Task<ProviderResult>> operation,
        TimeSpan timeout, SessionContext context)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
        cancellation.CancelAfter(timeout);
        try { return await operation(cancellation.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested)
        {
            throw new IOException("The cloud request timed out. Session files were retained; nothing was pasted.");
        }
    }

    private static void Guard(SessionContext context, Action action)
    {
        if (!context.TryCommit(action)) throw new OperationCanceledException(context.CancellationToken);
    }

    private async Task PreviewAsync(SessionContext context, string status)
    {
        try
        {
            metadata = metadata! with { Status = status };
            await Task.Run(() => Commit(context)).ConfigureAwait(false);
            await Task.Delay(previewDelay, context.CancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            await MarkFailureAsync(context, error).ConfigureAwait(false);
            throw;
        }
    }

    public void Deliver(SessionContext context)
    {
        metadata = metadata! with { Status = "audio-only-complete", FinishedUtc = DateTimeOffset.UtcNow };
        WriteMetadata();
    }

    public async Task CleanupCancelledAsync(SessionContext context)
    {
        if (folder is not null)
        {
            try { await Task.Run(folder.DeleteCancelled).ConfigureAwait(false); }
            catch (Exception error)
            {
                throw new IOException($"Could not delete cancelled session '{folder.DirectoryPath}'. Close any file using it and remove it manually. {error.Message}", error);
            }
        }
    }

    public Task CompleteHistoryAsync() => !settings.SaveSessionHistory && folder is not null
        ? Task.Run(folder.DeleteCancelled) : Task.CompletedTask;

    private void Commit(SessionContext context)
    {
        if (!context.TryCommit(WriteMetadata))
            throw new OperationCanceledException(context.CancellationToken);
    }

    private Task MarkFailureAsync(SessionContext context, Exception error) => Task.Run(() =>
    {
        if (folder is null || metadata is null)
            return;
        metadata = metadata with
        {
            Status = error is NoTranscriptException ? "no-transcript" : "failed", Error = error.Message, FinishedUtc = DateTimeOffset.UtcNow,
            Formatting = error is NoTranscriptException ? formatting is null ? "skipped" : "no-transcript" : metadata.Formatting
        };
        context.TryCommit(WriteMetadata);
    });

    private void WriteMetadata()
    {
        metadata = metadata! with
        {
            PreferredRoute = cloud?.Routing?.PreferredRoute,
            ProviderAttempts = cloud?.Routing?.Attempts ?? [],
            BackendAttempts = cloud?.Routing?.BackendAttempts ?? []
        };
        folder!.WriteMetadata(metadata);
    }
}
