using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Bunny.Core;
using Bunny.Infrastructure;

namespace Bunny.Tests;

internal static class Chunk4Tests
{
    public static IEnumerable<(string Name, Func<Task> Run)> All()
    {
        yield return ("PCM WAV header, sample format and duration are correct", () => WithFolder(WaveHeader));
        yield return ("PCM silence is zeroed and sample peaks are bounded", () => WithFolder(SilentAndPeak));
        yield return ("PCM writer refuses overwrite, malformed buffers and late writes", () => WithFolder(WriterGuards));
        yield return ("Session metadata writes atomically with ownership marker", () => WithFolder(Metadata));
        yield return ("Session cancellation preserves neighbouring recordings", () => WithFolder(Neighbours));
        yield return ("Tampered ownership refuses deletion", () => WithFolder(Tampering));
        yield return ("Unexpected subdirectories refuse deletion before removing files", () => WithFolder(Subdirectory));
        yield return ("Successful capture saves audio and honest audio-only metadata", () => WithFolder(Success));
        yield return ("Capture cancellation closes writer before deleting entire session", () => WithFolder(CancelCapture));
        yield return ("User cancellation wins over a simultaneous device failure", () => WithFolder(CancelDeviceFailure));
        yield return ("Cancellation during transcription preview deletes session", () => WithFolder(root => CancelPreview(root, SessionState.Transcribing)));
        yield return ("Cancellation during formatting preview deletes session", () => WithFolder(root => CancelPreview(root, SessionState.Formatting)));
        yield return ("Capture device failure retains partial WAV and failure metadata", () => WithFolder(DeviceFailure));
        yield return ("Empty and silent clips are rejected but preserved for inspection", () => WithFolder(EmptyAndSilent));
        yield return ("Locked cancelled file reports failure rather than claiming deletion", () => WithFolder(LockedCleanup));
        yield return ("Microphone choice persists; network session paths rejected", () => WithFolder(AudioSettings));
        yield return ("Storage failure cannot open microphone or overwrite existing files", () => WithFolder(StorageFailure));
    }

    private static Task WaveHeader(string root)
    {
        var path = Path.Combine(root, "audio.wav");
        using (var writer = new PcmWaveFile(path))
        {
            writer.Write(Samples(8000));
            writer.Write(Samples(8000));
            Check(writer.Duration == TimeSpan.FromSeconds(1));
            Check(writer.Peak == 0.03125);
        }
        var data = File.ReadAllBytes(path);
        Check(data.Length == 32044);
        Check(Encoding.ASCII.GetString(data, 0, 4) == "RIFF");
        Check(Encoding.ASCII.GetString(data, 8, 8) == "WAVEfmt ");
        Check(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4)) == 32036);
        Check(BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(20)) == 1);
        Check(BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(22)) == 1);
        Check(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(24)) == 16000);
        Check(BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(34)) == 16);
        Check(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(40)) == 32000);
        return Task.CompletedTask;
    }

    private static Task SilentAndPeak(string root)
    {
        var path = Path.Combine(root, "silent.wav");
        using (var writer = new PcmWaveFile(path))
        {
            writer.Write(Samples(100), silent: true);
            Check(writer.Peak == 0);
        }
        Check(File.ReadAllBytes(path).Skip(44).All(sample => sample == 0));
        using var peak = new PcmWaveFile(Path.Combine(root, "peak.wav"));
        peak.Write(new byte[] { 0, 128 });
        Check(peak.Peak == 1);
        return Task.CompletedTask;
    }

    private static Task WriterGuards(string root)
    {
        var path = Path.Combine(root, "existing.wav");
        using var writer = new PcmWaveFile(path);
        Throws<IOException>(() => new PcmWaveFile(path));
        Throws<InvalidDataException>(() => writer.Write(new byte[3]));
        writer.Dispose();
        writer.Dispose();
        Throws<ObjectDisposedException>(() => writer.Write(new byte[2]));
        Check(File.ReadAllBytes(path).Length == 44);
        return Task.CompletedTask;
    }

    private static Task Metadata(string root)
    {
        var id = Guid.NewGuid();
        var started = DateTimeOffset.UtcNow;
        var folder = SessionFolder.Create(root, id, started);
        folder.WriteMetadata(new { Status = "recording" });
        folder.WriteMetadata(new { Status = "complete" });
        Check(File.ReadAllText(Path.Combine(folder.DirectoryPath, "metadata.json")).Contains("complete"));
        Check(!Directory.GetFiles(folder.DirectoryPath, "*.tmp").Any());
        Throws<IOException>(() => SessionFolder.Create(root, id, started));
        folder.DeleteCancelled();
        Check(!Directory.Exists(folder.DirectoryPath));
        return Task.CompletedTask;
    }

    private static Task Neighbours(string root)
    {
        var previous = SessionFolder.Create(root, Guid.NewGuid(), DateTimeOffset.UtcNow);
        previous.WriteMetadata(new { Previous = true });
        var current = SessionFolder.Create(root, Guid.NewGuid(), DateTimeOffset.UtcNow);
        current.WriteMetadata(new { Current = true });
        current.DeleteCancelled();
        Check(Directory.Exists(previous.DirectoryPath) && !Directory.Exists(current.DirectoryPath));
        return Task.CompletedTask;
    }

    private static Task Tampering(string root)
    {
        var folder = SessionFolder.Create(root, Guid.NewGuid(), DateTimeOffset.UtcNow);
        File.WriteAllText(Path.Combine(folder.DirectoryPath, ".bunny-session"), "not owned");
        Throws<IOException>(folder.DeleteCancelled);
        Check(Directory.Exists(folder.DirectoryPath));
        return Task.CompletedTask;
    }

    private static Task Subdirectory(string root)
    {
        var folder = SessionFolder.Create(root, Guid.NewGuid(), DateTimeOffset.UtcNow);
        folder.WriteMetadata(new { Keep = true });
        Directory.CreateDirectory(Path.Combine(folder.DirectoryPath, "unexpected"));
        Throws<IOException>(folder.DeleteCancelled);
        Check(File.Exists(Path.Combine(folder.DirectoryPath, "metadata.json")));
        return Task.CompletedTask;
    }

    private static async Task Success(string root)
    {
        var pipeline = Pipeline(root, new FakeRecorder());
        pipeline.Finish();
        await new SessionCoordinator().RunAsync(pipeline);
        var directory = pipeline.DirectoryPath!;
        var metadata = ReadMetadata(directory);
        Check(metadata.Status == "audio-only-complete" && !metadata.AudioUploaded);
        Check(metadata.DataBytes == 8000 && metadata.DurationSeconds == 0.25 && metadata.HasSignal);
        Check(metadata.SampleRate == 16000 && metadata.Channels == 1 && metadata.BitsPerSample == 16);
        Check(metadata.AudioSha256?.Length == 64 && metadata.FinishedUtc is not null);
        Check(Directory.GetFiles(directory).Length == 3);
        Check(!File.Exists(Path.Combine(directory, "transcript.txt")));
    }

    private static async Task CancelCapture(string root)
    {
        var fake = new FakeRecorder { WaitForFinish = true };
        var pipeline = Pipeline(root, fake);
        var coordinator = new SessionCoordinator();
        var running = coordinator.RunAsync(pipeline);
        await fake.Started.Task;
        await coordinator.CancelAsync();
        await running;
        Check(fake.WriterClosed && !Directory.Exists(pipeline.DirectoryPath));
    }

    private static async Task CancelPreview(string root, SessionState stage)
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var coordinator = new SessionCoordinator(new InlineProgress(snapshot =>
        {
            if (snapshot.State == stage) reached.TrySetResult();
        }));
        var pipeline = Pipeline(root, new FakeRecorder(), TimeSpan.FromMilliseconds(stage == SessionState.Formatting ? 50 : 5000));
        var running = coordinator.RunAsync(pipeline);
        await reached.Task;
        await coordinator.CancelAsync();
        await running;
        Check(!Directory.Exists(pipeline.DirectoryPath));
    }

    private static async Task CancelDeviceFailure(string root)
    {
        var fake = new FakeRecorder { WaitForFinish = true, FailAfterCancellation = true };
        var pipeline = Pipeline(root, fake);
        var coordinator = new SessionCoordinator();
        var running = coordinator.RunAsync(pipeline);
        await fake.Started.Task;
        await coordinator.CancelAsync();
        await running;
        Check(fake.WriterClosed && !Directory.Exists(pipeline.DirectoryPath) && coordinator.Snapshot.Error is null);
    }

    private static async Task DeviceFailure(string root)
    {
        var pipeline = Pipeline(root, new FakeRecorder { Fail = true });
        await ThrowsAsync<IOException>(() => new SessionCoordinator().RunAsync(pipeline));
        Check(ReadMetadata(pipeline.DirectoryPath!).Status == "failed");
        Check(File.ReadAllBytes(Path.Combine(pipeline.DirectoryPath!, "audio.wav")).Length == 8044);
    }

    private static async Task EmptyAndSilent(string root)
    {
        foreach (var mode in new[] { "empty", "silent" })
        {
            var pipeline = Pipeline(root, new FakeRecorder { Mode = mode });
            await ThrowsAsync<InvalidDataException>(() => new SessionCoordinator().RunAsync(pipeline));
            Check(ReadMetadata(pipeline.DirectoryPath!).Status == "failed");
            Check(File.Exists(Path.Combine(pipeline.DirectoryPath!, "audio.wav")));
        }
    }

    private static async Task LockedCleanup(string root)
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var coordinator = new SessionCoordinator(new InlineProgress(snapshot =>
        {
            if (snapshot.State == SessionState.Transcribing) reached.TrySetResult();
        }));
        var pipeline = Pipeline(root, new FakeRecorder(), TimeSpan.FromSeconds(5));
        var running = coordinator.RunAsync(pipeline);
        await reached.Task;
        using (var locked = new FileStream(Path.Combine(pipeline.DirectoryPath!, "audio.wav"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await coordinator.CancelAsync();
            await ThrowsAsync<IOException>(() => running);
            Check(Directory.Exists(pipeline.DirectoryPath) && coordinator.Snapshot.Error?.Contains("Could not delete") == true);
        }
    }

    private static Task AudioSettings(string root)
    {
        var store = new SettingsStore(Path.Combine(root, "settings.json"));
        store.Save(new AppSettings { SessionsRoot = root, MicrophoneId = "test-device-id" });
        Check(store.Load().MicrophoneId == "test-device-id");
        Throws<InvalidDataException>(() => new AppSettings { SessionsRoot = @"\\server\share\recordings" }.Validate());
        return Task.CompletedTask;
    }

    private static async Task StorageFailure(string root)
    {
        var existingFile = Path.Combine(root, "not-a-folder");
        File.WriteAllText(existingFile, "keep this file");
        var fake = new FakeRecorder();
        var pipeline = Pipeline(existingFile, fake);
        await ThrowsAsync<IOException>(() => new SessionCoordinator().RunAsync(pipeline));
        Check(!fake.Started.Task.IsCompleted && File.ReadAllText(existingFile) == "keep this file");
    }

    private static AudioSessionPipeline Pipeline(string root, FakeRecorder fake, TimeSpan? delay = null) =>
        new(new AppSettings { SessionsRoot = root, SaveSessionHistory = true }, fake, false, previewDelay: delay ?? TimeSpan.Zero);

    private static AudioSessionMetadata ReadMetadata(string directory) =>
        JsonSerializer.Deserialize<AudioSessionMetadata>(File.ReadAllText(Path.Combine(directory, "metadata.json")))!;

    private static byte[] Samples(int count)
    {
        var data = new byte[count * 2];
        for (var index = 0; index < count; index++)
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(index * 2), 1024);
        return data;
    }

    private static async Task WithFolder(Func<string, Task> action)
    {
        var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "test-data"));
        var root = Path.Combine(parent, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try { await action(root); }
        finally
        {
            Check(Path.GetDirectoryName(Path.GetFullPath(root)) == parent);
            Directory.Delete(root, recursive: true);
        }
    }

    private static void Check(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Audio/session assertion failed.");
    }

    private static void Throws<TException>(Action action) where TException : Exception
    {
        try { action(); }
        catch (TException) { return; }
        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }

    private static async Task ThrowsAsync<TException>(Func<Task> action) where TException : Exception
    {
        try { await action(); }
        catch (TException) { return; }
        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }

    private sealed class InlineProgress(Action<SessionSnapshot> action) : IProgress<SessionSnapshot>
    {
        public void Report(SessionSnapshot value) => action(value);
    }

    private sealed class FakeRecorder : IAudioRecorder
    {
        public bool WaitForFinish { get; init; }
        public bool Fail { get; init; }
        public bool FailAfterCancellation { get; init; }
        public string Mode { get; init; } = "signal";
        public bool WriterClosed { get; private set; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<AudioRecordingResult> RecordAsync(string path, RecordingRequest request, Task finish,
            IProgress<RecordingMeter>? meter, CancellationToken cancellationToken)
        {
            var writer = new PcmWaveFile(path);
            try
            {
                if (Mode != "empty") writer.Write(Samples(4000), silent: Mode == "silent");
                Started.TrySetResult();
                if (WaitForFinish)
                {
                    try { await finish.WaitAsync(cancellationToken); }
                    catch (OperationCanceledException) when (FailAfterCancellation)
                    {
                        throw new IOException("Device failed while being cancelled.");
                    }
                }
                if (Fail) throw new IOException("Test device removed.");
                return new AudioRecordingResult(writer.Duration, writer.DataBytes, writer.Peak, "Synthetic test device", "user");
            }
            finally { writer.Dispose(); WriterClosed = true; }
        }
    }
}
