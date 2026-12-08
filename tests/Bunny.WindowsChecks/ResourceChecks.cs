using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Bunny.App;
using Bunny.Core;
using Bunny.Infrastructure;

namespace Bunny.WindowsChecks;

internal static class ResourceChecks
{
    private sealed record Reading(double Seconds, double CpuSeconds, double PrivateMiB, double WorkingSetMiB, int Handles, int Threads);
    private sealed record Phase(string Name, double Seconds, double CpuPercentMachine, double ObservedPeakPrivateMiB, double ObservedPeakWorkingSetMiB, Reading Start, Reading End);

    public static async Task RunAsync(string[] arguments)
    {
        using var cancellation = new CancellationTokenSource();
        var window = new OverlayWindow(() => cancellation.Cancel(), () => cancellation.Cancel(), () => { }, () => cancellation.Cancel())
        { Title = "Bunny resource check" };
        var root = Path.Combine(Directory.GetCurrentDirectory(), "artifacts", "resources", "component-" + DateTimeOffset.UtcNow.ToString("yyyyMMddTHHmmssfffZ"));
        Directory.CreateDirectory(root);
        var phases = new List<Phase>();
        try
        {
            await Task.Delay(3000, cancellation.Token);
            phases.Add(await MeasureAsync("component-hidden-idle", () => Task.Delay(8000, cancellation.Token)));
            window.Present(SessionState.Idle, OverlayMode.Persistent, false, "Resource check · idle overlay");
            await Task.Delay(2000, cancellation.Token);
            phases.Add(await MeasureAsync("component-visible-idle", () => Task.Delay(8000, cancellation.Token)));
            var microphone = arguments.Contains("--include-microphone");
            if (microphone)
                phases.Add(await MeasureAsync("component-real-microphone", () => CaptureAsync(root, window, TimeSpan.FromSeconds(6), cancellation.Token)));

            var providers = new LocalProviders();
            async Task Batch(int count)
            {
                for (var index = 0; index < count; index++)
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    var pipeline = new AudioSessionPipeline(new AppSettings { SessionsRoot = Path.Combine(root, "synthetic-sessions"), SaveSessionHistory = true }, new SyntheticRecorder(), false,
                        cloud: new CloudSessionServices(providers, providers, "Test only", "synthetic", new DiscardDelivery()));
                    await new SessionCoordinator().RunAsync(pipeline);
                    var folder = Directory.GetDirectories(Path.Combine(root, "synthetic-sessions")).Single();
                    var marker = Guid.Parse(File.ReadAllText(Path.Combine(folder, ".bunny-session")));
                    SessionFolderForCleanup(root, folder, marker);
                }
                if (microphone) await CaptureAsync(root, window, TimeSpan.FromSeconds(1), cancellation.Token);
                await Task.Delay(1000, cancellation.Token);
            }
            await Batch(5);
            phases.Add(await MeasureAsync("component-repeated-use-batch-1", () => Batch(15)));
            phases.Add(await MeasureAsync("component-repeated-use-batch-2", () => Batch(15)));
            window.Present(SessionState.Idle, OverlayMode.Hidden, false);
            phases.Add(await MeasureAsync("component-post-use-hidden-idle", () => Task.Delay(8000, cancellation.Token)));
            var report = new
            {
                Scope = "Separate WPF/audio/provider component harness; not the full tray/hotkey app process. Measurements use phase-boundary snapshots to avoid a sampling timer adding idle CPU. Observed peaks are boundary samples, not absolute high-water marks. No forced GC or working-set trimming.",
                MicrophoneIncluded = microphone, NewlyCapturedAudioUploaded = false, ClipboardTouched = false,
                SyntheticSessions = 35, RealMicrophoneRuns = microphone ? 4 : 0, Phases = phases
            };
            var path = Path.Combine(root, "report.json");
            File.WriteAllText(path, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine(JsonSerializer.Serialize(new { Report = path, Phases = phases }, new JsonSerializerOptions { WriteIndented = true }));
        }
        finally { window.CloseForExit(); }
    }

    private static async Task CaptureAsync(string root, OverlayWindow window, TimeSpan duration, CancellationToken token)
    {
        var folder = SessionFolder.Create(Path.Combine(root, "temporary-capture"), Guid.NewGuid(), DateTimeOffset.UtcNow);
        window.Present(SessionState.Recording, OverlayMode.Persistent, false, "Resource check · local microphone; clip deleted", true);
        try
        {
            var meter = new Progress<RecordingMeter>(window.UpdateMeter);
            await new MicrophoneRecorder().RecordAsync(folder.AudioPath, new RecordingRequest(null, duration),
                new TaskCompletionSource().Task, meter, token);
        }
        finally { folder.DeleteCancelled(); }
        window.Present(SessionState.Idle, OverlayMode.Persistent, false, "Resource check · measuring cleanup");
    }

    private static void SessionFolderForCleanup(string root, string folder, Guid marker)
    {
        var sessions = Path.GetFullPath(Path.Combine(root, "synthetic-sessions"));
        if (Path.GetDirectoryName(Path.GetFullPath(folder)) != sessions || File.ReadAllText(Path.Combine(folder, ".bunny-session")) != marker.ToString("N"))
            throw new IOException("Synthetic resource check ownership changed.");
        foreach (var file in Directory.GetFiles(folder)) File.Delete(file);
        Directory.Delete(folder, recursive: false);
    }

    private static async Task<Phase> MeasureAsync(string name, Func<Task> operation)
    {
        using var process = Process.GetCurrentProcess();
        var watch = Stopwatch.StartNew();
        Reading Read()
        {
            process.Refresh();
            return new Reading(watch.Elapsed.TotalSeconds, process.TotalProcessorTime.TotalSeconds,
                process.PrivateMemorySize64 / 1048576.0, process.WorkingSet64 / 1048576.0, process.HandleCount, process.Threads.Count);
        }
        var start = Read();
        await operation();
        var end = Read();
        var result = new Phase(name, watch.Elapsed.TotalSeconds,
            100 * (end.CpuSeconds - start.CpuSeconds) / watch.Elapsed.TotalSeconds / Environment.ProcessorCount,
            Math.Max(start.PrivateMiB, end.PrivateMiB), Math.Max(start.WorkingSetMiB, end.WorkingSetMiB), start, end);
        Console.WriteLine($"Measured {name}: CPU {result.CpuPercentMachine:F3}%, observed private peak {result.ObservedPeakPrivateMiB:F1} MiB, handles {start.Handles}→{end.Handles}");
        return result;
    }

    private sealed class SyntheticRecorder : IAudioRecorder
    {
        public Task<AudioRecordingResult> RecordAsync(string path, RecordingRequest request, Task finish, IProgress<RecordingMeter>? meter, CancellationToken token)
        {
            using var wave = new PcmWaveFile(path); var bytes = new byte[32000];
            for (var offset = 0; offset < bytes.Length; offset += 2) bytes[offset + 1] = 32;
            wave.Write(bytes);
            return Task.FromResult(new AudioRecordingResult(TimeSpan.FromSeconds(1), wave.DataBytes, wave.Peak, "Synthetic", "test"));
        }
    }
    private sealed class LocalProviders : ITranscriber, IFormatter
    {
        public Task<ProviderResult> TranscribeAsync(string path, CancellationToken token) => Task.FromResult(new ProviderResult("Synthetic test words", "Synthetic", "ASR"));
        public Task<ProviderResult> FormatAsync(string text, string prompt, CancellationToken token) => Task.FromResult(new ProviderResult("Synthetic test words.", "Synthetic", "formatter"));
    }
    private sealed class DiscardDelivery : ITextDelivery
    {
        public Task<DeliveryResult> DeliverAsync(string text, SessionContext context)
        {
            if (!context.TryComplete(() => { })) throw new OperationCanceledException(context.CancellationToken);
            return Task.FromResult(new DeliveryResult(false, "Resource check: no clipboard or paste performed") { Copied = false });
        }
    }
}
