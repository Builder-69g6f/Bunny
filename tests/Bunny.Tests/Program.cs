using Bunny.Core;
using Bunny.Infrastructure;

namespace Bunny.Tests;

internal static class Program
{
    private static async Task<int> Main(string[] arguments)
    {
        var tests = new List<(string Name, Func<Task> Run)>
        {
            ("Successful stages run in order and return to Idle", Success),
            ("Overlapping sessions are rejected", Overlap),
            ("Cancellation at recording blocks late commits", () => Cancellation("record")),
            ("Cancellation at transcription blocks late commits", () => Cancellation("transcribe")),
            ("Cancellation at formatting blocks late commits", () => Cancellation("format")),
            ("Cancellation waits for an uncooperative stage", Uncooperative),
            ("Cancellation waits for cleanup and blocks restart", CleanupWait),
            ("Cleanup failure is reported and coordinator recovers", CleanupFailure),
            ("Stage failure is reported without deleting ordinary failure data", StageFailure),
            ("Previous session cannot commit into a new one", StaleSession),
            ("Cancellation while idle is harmless", () => new SessionCoordinator().CancelAsync()),
            ("Settings round-trip and atomic replacement", SettingsRoundTrip),
            ("Invalid settings are rejected, not silently overwritten", InvalidSettings),
            ("Session paths are unique and stay under root", Paths),
            ("Traversal and invalid artifact names are rejected", Traversal),
            ("Named mutex excludes another thread and releases", InstanceOwnership),
            ("Persistent overlay survives session completion", PersistentOverlay),
            ("Temporary overlay hides on completion", TransientOverlay),
            ("Pinned overlay stays pinned across temporary triggers", PinnedOverlay),
            ("Hidden overlay stays hidden after late completion", HiddenOverlay),
            ("Shortcut validation and readable chords", Shortcuts),
            ("Legacy settings load with default shortcut", LegacySettings),
            ("Overlay shortcuts only apply while visible outside active settings", OverlayShortcutScope)
        };
        tests.AddRange(Chunk3Tests.All());
        tests.AddRange(Chunk4Tests.All());
        tests.AddRange(Chunk7Tests.All());
        tests.AddRange(ClipboardDeliveryTests.All());
        tests.AddRange(ProductionTests.All());
        tests.AddRange(ProductionPipelineTests.All());
        var failures = 0;
        foreach (var test in tests)
        {
            try
            {
                await test.Run().WaitAsync(TimeSpan.FromSeconds(10));
                Console.WriteLine($"PASS {test.Name}");
            }
            catch (Exception error)
            {
                failures++;
                Console.WriteLine($"FAIL {test.Name}: {error}");
            }
        }
        Console.WriteLine($"\n{tests.Count - failures}/{tests.Count} passed.");
        return failures == 0 ? 0 : 1;
    }

    private static async Task Success()
    {
        var states = new List<SessionState>();
        var coordinator = new SessionCoordinator(new InlineProgress(snapshot => states.Add(snapshot.State)));
        var pipeline = new Pipeline();
        await coordinator.RunAsync(pipeline);
        Check(pipeline.Deliveries == 1 && pipeline.Cleanups == 0, "Wrong delivery or cleanup count.");
        Check(states.SequenceEqual(new[] { SessionState.Recording, SessionState.Transcribing, SessionState.Formatting, SessionState.Delivering, SessionState.Idle }), "Wrong state order.");
        Check(!pipeline.Context!.TryCommit(() => throw new Exception("Stale action ran.")), "Completed context accepted.");
    }

    private static async Task Overlap()
    {
        var coordinator = new SessionCoordinator();
        var pipeline = new Pipeline { PauseAt = "record" };
        var running = coordinator.RunAsync(pipeline);
        await pipeline.Reached.Task;
        Throws<InvalidOperationException>(() => coordinator.RunAsync(new Pipeline()));
        await coordinator.CancelAsync();
        await running;
    }

    private static async Task Cancellation(string stage)
    {
        var coordinator = new SessionCoordinator();
        var pipeline = new Pipeline { PauseAt = stage };
        var running = coordinator.RunAsync(pipeline);
        await pipeline.Reached.Task;
        await coordinator.CancelAsync();
        await running;
        Check(pipeline.Cleanups == 1 && pipeline.Deliveries == 0, "Cancelled session delivered or missed cleanup.");
        Check(coordinator.Snapshot.State == SessionState.Idle, "Not idle after cancellation.");
        Check(!pipeline.Context!.TryCommit(() => throw new Exception("Late commit ran.")), "Cancelled context accepted.");
    }

    private static async Task Uncooperative()
    {
        var coordinator = new SessionCoordinator();
        var pipeline = new Pipeline { PauseAt = "transcribe", IgnoreCancellation = true };
        var running = coordinator.RunAsync(pipeline);
        await pipeline.Reached.Task;
        var cancelling = coordinator.CancelAsync();
        Check(!cancelling.IsCompleted, "Cancellation returned while a stage was still active.");
        Check(coordinator.Snapshot.State == SessionState.Cancelling, "Missing cancelling state.");
        Check(!pipeline.Context!.TryCommit(() => throw new Exception("Late response committed.")), "Late response accepted.");
        Throws<InvalidOperationException>(() => coordinator.RunAsync(new Pipeline()));
        pipeline.Release.TrySetResult();
        await Task.WhenAll(running, cancelling);
        Check(pipeline.Deliveries == 0 && pipeline.Cleanups == 1, "Uncooperative stage escaped cancellation.");
    }

    private static async Task CleanupWait()
    {
        var coordinator = new SessionCoordinator();
        var pipeline = new Pipeline { PauseAt = "record", PauseCleanup = true };
        var running = coordinator.RunAsync(pipeline);
        await pipeline.Reached.Task;
        var cancelling = coordinator.CancelAsync();
        await pipeline.CleanupReached.Task;
        Check(!cancelling.IsCompleted, "Returned before cleanup.");
        Throws<InvalidOperationException>(() => coordinator.RunAsync(new Pipeline()));
        pipeline.CleanupRelease.TrySetResult();
        await Task.WhenAll(running, cancelling);
        await coordinator.RunAsync(new Pipeline());
    }

    private static async Task CleanupFailure()
    {
        var coordinator = new SessionCoordinator();
        var pipeline = new Pipeline { PauseAt = "record", FailCleanup = true };
        var running = coordinator.RunAsync(pipeline);
        await pipeline.Reached.Task;
        await coordinator.CancelAsync();
        await ThrowsAsync<IOException>(() => running);
        Check(coordinator.Snapshot.Error == "Cleanup failed.", "Cleanup error lost.");
        await coordinator.RunAsync(new Pipeline());
    }

    private static async Task StageFailure()
    {
        var coordinator = new SessionCoordinator();
        var pipeline = new Pipeline { FailAt = "transcribe" };
        await ThrowsAsync<IOException>(() => coordinator.RunAsync(pipeline));
        Check(coordinator.Snapshot.Error == "Stage failed." && pipeline.Cleanups == 0, "Failure data cleanup policy violated.");
        Check(pipeline.Deliveries == 0, "Failed session delivered.");
        await coordinator.RunAsync(new Pipeline());
    }

    private static async Task StaleSession()
    {
        var coordinator = new SessionCoordinator();
        var old = new Pipeline();
        await coordinator.RunAsync(old);
        var next = new Pipeline { PauseAt = "record" };
        var running = coordinator.RunAsync(next);
        await next.Reached.Task;
        Check(!old.Context!.TryCommit(() => throw new Exception("Old session wrote into new session.")), "Old identity accepted.");
        await coordinator.CancelAsync();
        await running;
    }

    private static Task SettingsRoundTrip() => WithDirectory(root =>
    {
        var store = new SettingsStore(Path.Combine(root, "settings.json"));
        Check(store.Load().Version == 1 && !File.Exists(store.FilePath), "Default load created a file.");
        var settings = new AppSettings { SessionsRoot = Path.Combine(root, "Sessions") };
        store.Save(settings);
        Check(store.Load() == settings, "Settings did not round-trip.");
        store.Save(settings with { LaunchAtSignIn = true, SettingsOpenMaximized = true, Theme = AppTheme.Light });
        Check(store.Load().LaunchAtSignIn && store.Load().SettingsOpenMaximized && store.Load().Theme == AppTheme.Light, "Replacement save, theme or Settings view preference failed.");
        Check(Directory.GetFiles(root).Length == 1, "Temporary settings file leaked.");
    });

    private static Task InvalidSettings() => WithDirectory(root =>
    {
        var store = new SettingsStore(Path.Combine(root, "settings.json"));
        Throws<InvalidDataException>(() => store.Save(new AppSettings { SessionsRoot = "relative" }));
        Throws<InvalidDataException>(() => store.Save(new AppSettings { Version = 999 }));
        Throws<InvalidDataException>(() => store.Save(new AppSettings { Theme = (AppTheme)999 }));
        File.WriteAllText(store.FilePath, "invalid JSON");
        Throws<System.Text.Json.JsonException>(() => store.Load());
        Check(File.ReadAllText(store.FilePath) == "invalid JSON", "Invalid settings were overwritten.");
    });

    private static Task Paths() => WithDirectory(root =>
    {
        var paths = new SessionPaths(root);
        var timestamp = DateTimeOffset.UtcNow;
        var first = paths.GetSessionDirectory(Guid.NewGuid(), timestamp);
        var second = paths.GetSessionDirectory(Guid.NewGuid(), timestamp);
        Check(first != second, "Path collision.");
        Check(Path.GetDirectoryName(first) == root, "Session escaped root.");
        Check(!Directory.Exists(first), "Path allocation unexpectedly created a folder.");
        Check(paths.GetArtifactPath(first, "audio.wav") == Path.Combine(first, "audio.wav"), "Artifact path wrong.");
    });

    private static Task Traversal() => WithDirectory(root =>
    {
        var paths = new SessionPaths(root);
        var session = paths.GetSessionDirectory(Guid.NewGuid(), DateTimeOffset.UtcNow);
        foreach (var name in new[] { "..", "../outside.txt", "sub/file.txt", "bad:name", "trailing.", " " })
            Throws<ArgumentException>(() => paths.GetArtifactPath(session, name));
        Throws<ArgumentException>(() => paths.GetArtifactPath(Path.Combine(root, "..", "outside"), "audio.wav"));
        Throws<ArgumentException>(() => paths.GetArtifactPath(root, "audio.wav"));
        Throws<ArgumentException>(() => paths.GetSessionDirectory(Guid.Empty, DateTimeOffset.UtcNow));
    });

    private static Task InstanceOwnership()
    {
        var name = "Local\\Bunny.Tests." + Guid.NewGuid().ToString("N");
        using (var primary = new SingleInstance(name))
        {
            Check(primary.IsPrimary, "First instance rejected.");
            var otherWasPrimary = true;
            var thread = new Thread(() =>
            {
                using var other = new SingleInstance(name);
                otherWasPrimary = other.IsPrimary;
            });
            thread.Start();
            thread.Join();
            Check(!otherWasPrimary, "Second instance accepted.");
        }
        using var restarted = new SingleInstance(name);
        Check(restarted.IsPrimary, "Instance lock was not released.");
        return Task.CompletedTask;
    }

    private static Task PersistentOverlay()
    {
        var presentation = new OverlayPresentation();
        Check(!presentation.IsVisible, "Overlay did not start hidden.");
        presentation.Begin(OverlayMode.Persistent);
        presentation.Complete();
        Check(presentation.Mode == OverlayMode.Persistent, "Persistent overlay was dismissed.");
        return Task.CompletedTask;
    }

    private static Task TransientOverlay()
    {
        var presentation = new OverlayPresentation();
        presentation.Begin(OverlayMode.Transient);
        Check(presentation.IsVisible, "Temporary overlay was not shown.");
        presentation.Complete();
        Check(!presentation.IsVisible, "Temporary overlay stayed visible.");
        return Task.CompletedTask;
    }

    private static Task PinnedOverlay()
    {
        var presentation = new OverlayPresentation();
        presentation.ShowPersistent();
        presentation.Begin(OverlayMode.Transient);
        presentation.Complete();
        Check(presentation.Mode == OverlayMode.Persistent, "Temporary trigger removed persistent mode.");
        return Task.CompletedTask;
    }

    private static Task HiddenOverlay()
    {
        var presentation = new OverlayPresentation();
        presentation.Begin(OverlayMode.Persistent);
        presentation.Hide();
        presentation.Complete();
        Check(!presentation.IsVisible, "Completion re-showed hidden overlay.");
        Throws<ArgumentException>(() => presentation.Begin(OverlayMode.Hidden));
        return Task.CompletedTask;
    }

    private static Task OverlayShortcutScope()
    {
        var presentation = new OverlayPresentation();
        Check(!presentation.NeedsOverlayShortcuts(false), "Hidden Bunny stole shortcuts.");
        presentation.ShowPersistent();
        Check(presentation.NeedsOverlayShortcuts(false), "Visible non-focused overlay has no shortcuts.");
        Check(!presentation.NeedsOverlayShortcuts(true), "Overlay overrides settings shortcut capture.");
        presentation.Hide();
        Check(!presentation.NeedsOverlayShortcuts(false), "Hiding did not release shortcuts.");
        presentation.Begin(OverlayMode.Transient);
        Check(presentation.NeedsOverlayShortcuts(false), "Temporary overlay has no shortcuts.");
        presentation.Complete();
        Check(!presentation.NeedsOverlayShortcuts(false), "Finished temporary session kept shortcuts.");
        return Task.CompletedTask;
    }

    private static Task Shortcuts()
    {
        new ShortcutSettings { Key = "RightCtrl" }.Validate();
        var chord = new ShortcutSettings { Key = "F8", Modifiers = ShortcutModifiers.Control | ShortcutModifiers.Shift };
        chord.Validate();
        Check(chord.ToString() == "Ctrl + Shift + F8", "Chord display is incorrect.");
        Throws<InvalidDataException>(() => new ShortcutSettings { Key = "Q", Modifiers = ShortcutModifiers.Control }.Validate());
        Throws<InvalidDataException>(() => new ShortcutSettings { Key = "OemComma", Modifiers = ShortcutModifiers.Control }.Validate());
        Throws<InvalidDataException>(() => new ShortcutSettings { Key = "Escape" }.Validate());
        Throws<InvalidDataException>(() => new ShortcutSettings { Key = "F4", Modifiers = ShortcutModifiers.Alt }.Validate());
        Throws<InvalidDataException>(() => new ShortcutSettings { Modifiers = (ShortcutModifiers)256 }.Validate());
        return Task.CompletedTask;
    }

    private static Task LegacySettings() => WithDirectory(root =>
    {
        var store = new SettingsStore(Path.Combine(root, "settings.json"));
        File.WriteAllText(store.FilePath, "{\"Version\":1,\"LaunchAtSignIn\":false}");
        Check(store.Load().Shortcut.Key == "RightCtrl" && store.Load().SettingsOpenMaximized && store.Load().Theme == AppTheme.Dark, "Existing settings lost compatibility or no longer default to maximized, dark Settings.");
        var updated = store.Load() with { Shortcut = new ShortcutSettings { Key = "RightCtrl" } };
        store.Save(updated);
        Check(store.Load().Shortcut.Key == "RightCtrl", "Captured shortcut did not persist.");
    });

    private static Task WithDirectory(Action<string> action)
    {
        var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "test-data"));
        var root = Path.Combine(parent, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try { action(root); }
        finally
        {
            Check(Path.GetDirectoryName(Path.GetFullPath(root)) == parent, "Unsafe test cleanup path.");
            Directory.Delete(root, recursive: true);
        }
        return Task.CompletedTask;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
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

    private sealed class InlineProgress(Action<SessionSnapshot> callback) : IProgress<SessionSnapshot>
    {
        public void Report(SessionSnapshot value) => callback(value);
    }

    private sealed class Pipeline : ISessionPipeline
    {
        public string? PauseAt { get; init; }
        public string? FailAt { get; init; }
        public bool IgnoreCancellation { get; init; }
        public bool PauseCleanup { get; init; }
        public bool FailCleanup { get; init; }
        public SessionContext? Context { get; private set; }
        public int Deliveries { get; private set; }
        public int Cleanups { get; private set; }
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource CleanupReached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource CleanupRelease { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task RecordAsync(SessionContext context) => Stage("record", context);
        public Task TranscribeAsync(SessionContext context) => Stage("transcribe", context);
        public Task FormatAsync(SessionContext context) => Stage("format", context);
        public void Deliver(SessionContext context) => Deliveries++;

        public async Task CleanupCancelledAsync(SessionContext context)
        {
            Cleanups++;
            CleanupReached.TrySetResult();
            if (PauseCleanup)
                await CleanupRelease.Task;
            if (FailCleanup)
                throw new IOException("Cleanup failed.");
        }

        private async Task Stage(string name, SessionContext context)
        {
            Context = context;
            if (FailAt == name)
                throw new IOException("Stage failed.");
            if (PauseAt != name)
                return;
            Reached.TrySetResult();
            if (IgnoreCancellation)
                await Release.Task;
            else
                await Release.Task.WaitAsync(context.CancellationToken);
        }
    }
}
