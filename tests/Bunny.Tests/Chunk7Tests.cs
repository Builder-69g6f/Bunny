using Bunny.Core;
using Bunny.Infrastructure;

namespace Bunny.Tests;

internal static class Chunk7Tests
{
    public static IEnumerable<(string Name, Func<Task> Run)> All()
    {
        yield return ("Lifecycle starts ready and suspend blocks activation immediately", Suspend);
        yield return ("Resume stays blocked until cleanup and recovery complete", Resume);
        yield return ("Stale resume cannot reopen activation after a later suspend", StaleResume);
        yield return ("Power resume cannot unlock a still-locked Windows session", LockedResume);
        yield return ("Session unlock cannot resume a still-suspended computer", SuspendedUnlock);
        yield return ("Shutdown is terminal despite later resume or unlock events", Stop);
        yield return ("Repeated recovery events accept only the newest transition", RepeatedResume);
        yield return ("Concurrent lifecycle notifications cannot reverse shutdown", ConcurrentStop);
        yield return ("Startup executable paths are quoted and use background-only launch", StartupCommand);
        yield return ("Dotnet-hosted startup includes a quoted assembly path", DotnetCommand);
        yield return ("Invalid startup paths and oversized commands are rejected", InvalidStartup);
        yield return ("Startup registration is idempotent and removes only its own value", StartupApply);
        yield return ("Startup rollback restores the exact previous command", StartupRollback);
        yield return ("Startup access failure propagates instead of claiming success", StartupFailure);
        yield return ("Lifecycle cancellation prevents a paused session from committing late output", CancelSession);
        yield return ("Shutdown cancellation waits for owned cleanup before completing", StopWaits);
        yield return ("Abandoned instance mutex can be recovered after its owner exits", AbandonedInstance);
    }

    private static Task Suspend()
    {
        var gate = new LifecycleGate(); Check(gate.IsReady, "Initial lifecycle blocked.");
        var ticket = gate.Signal(LifecycleSignal.Suspend);
        Check(!gate.IsReady && !gate.CanRecover(ticket) && !gate.CompleteRecovery(ticket), "Suspend did not fence starts.");
        return Task.CompletedTask;
    }
    private static Task Resume()
    {
        var gate = new LifecycleGate(); gate.Signal(LifecycleSignal.Suspend);
        var ticket = gate.Signal(LifecycleSignal.Resume);
        Check(!gate.IsReady && gate.CanRecover(ticket), "Resume allowed activation before cleanup.");
        Check(gate.CompleteRecovery(ticket) && gate.IsReady, "Recovery did not become ready."); return Task.CompletedTask;
    }
    private static Task StaleResume()
    {
        var gate = new LifecycleGate(); var old = gate.Signal(LifecycleSignal.Resume); gate.Signal(LifecycleSignal.Suspend);
        Check(!gate.CompleteRecovery(old) && !gate.IsReady, "Stale resume enabled hotkeys."); return Task.CompletedTask;
    }
    private static Task LockedResume()
    {
        var gate = new LifecycleGate(); gate.Signal(LifecycleSignal.Lock); gate.Signal(LifecycleSignal.Suspend);
        Check(!gate.CompleteRecovery(gate.Signal(LifecycleSignal.Resume)), "Power resume cleared session lock.");
        Check(gate.CompleteRecovery(gate.Signal(LifecycleSignal.Unlock)), "Unlock could not recover."); return Task.CompletedTask;
    }
    private static Task SuspendedUnlock()
    {
        var gate = new LifecycleGate(); gate.Signal(LifecycleSignal.Suspend); gate.Signal(LifecycleSignal.Lock);
        Check(!gate.CompleteRecovery(gate.Signal(LifecycleSignal.Unlock)), "Unlock cleared suspend.");
        Check(gate.CompleteRecovery(gate.Signal(LifecycleSignal.Resume)), "Power resume could not recover."); return Task.CompletedTask;
    }
    private static Task Stop()
    {
        var gate = new LifecycleGate(); gate.Signal(LifecycleSignal.Stop);
        Check(!gate.CompleteRecovery(gate.Signal(LifecycleSignal.Resume)) && !gate.CompleteRecovery(gate.Signal(LifecycleSignal.Unlock)) && !gate.IsReady, "Shutdown was reversed.");
        return Task.CompletedTask;
    }
    private static Task RepeatedResume()
    {
        var gate = new LifecycleGate(); var first = gate.Signal(LifecycleSignal.Resume); var second = gate.Signal(LifecycleSignal.Resume);
        Check(!gate.CompleteRecovery(first) && gate.CompleteRecovery(second), "Old event replaced newest recovery."); return Task.CompletedTask;
    }
    private static async Task ConcurrentStop()
    {
        var gate = new LifecycleGate();
        await Task.WhenAll(Enumerable.Range(0, 40).Select(index => Task.Run(() => gate.Signal(index == 12 ? LifecycleSignal.Stop : index % 2 == 0 ? LifecycleSignal.Resume : LifecycleSignal.Suspend))));
        Check(!gate.CompleteRecovery(gate.Signal(LifecycleSignal.Unlock)) && !gate.IsReady, "Concurrent event reversed stop.");
    }
    private static Task StartupCommand()
    {
        var command = StartupRegistration.BuildCommand(@"D:\Bunny App\Bunny.App.exe", @"D:\Bunny App\Bunny.App.dll");
        Check(command == "\"D:\\Bunny App\\Bunny.App.exe\" --background" && !command.Contains("--settings"), "Unsafe startup quoting."); return Task.CompletedTask;
    }
    private static Task DotnetCommand()
    {
        var command = StartupRegistration.BuildCommand(@"C:\Program Files\dotnet\dotnet.exe", @"D:\Bunny App\Bunny.App.dll");
        Check(command == "\"C:\\Program Files\\dotnet\\dotnet.exe\" \"D:\\Bunny App\\Bunny.App.dll\" --background", "Assembly path missing."); return Task.CompletedTask;
    }
    private static Task InvalidStartup()
    {
        Throws<InvalidDataException>(() => StartupRegistration.BuildCommand("relative.exe", "relative.dll"));
        Throws<InvalidDataException>(() => StartupRegistration.BuildCommand("D:\\bad\"path.exe", "unused"));
        Throws<InvalidDataException>(() => new StartupRegistration(new Values(), new string('x', 261) + " --background").Apply(true));
        return Task.CompletedTask;
    }
    private static Task StartupApply()
    {
        var values = new Values(); var startup = new StartupRegistration(values, "\"D:\\Bunny.exe\" --background");
        startup.Apply(true); startup.Apply(true);
        Check(startup.IsRegistered && values.Writes == 1, "Repeated startup save rewrote entry.");
        startup.Apply(false); startup.Apply(false);
        Check(values.Value is null && values.Writes == 2, "Disable did not remove own entry."); return Task.CompletedTask;
    }
    private static Task StartupRollback()
    {
        var values = new Values { Value = "previous exact command" };
        var startup = new StartupRegistration(values, "\"D:\\Bunny.exe\" --background"); var previous = startup.Read();
        startup.Apply(true); startup.Restore(previous);
        Check(values.Value == "previous exact command", "Rollback lost prior startup value."); return Task.CompletedTask;
    }
    private static Task StartupFailure()
    {
        var startup = new StartupRegistration(new Values { Denied = true }, "\"D:\\Bunny.exe\" --background");
        Throws<UnauthorizedAccessException>(() => startup.Apply(true)); return Task.CompletedTask;
    }
    private static async Task CancelSession()
    {
        var pipeline = new PausedPipeline(); var coordinator = new SessionCoordinator(); var gate = new LifecycleGate();
        var running = coordinator.RunAsync(pipeline); await pipeline.Started.Task;
        gate.Signal(LifecycleSignal.Suspend); var cancelled = coordinator.CancelAsync();
        pipeline.Release.SetResult(); await Task.WhenAll(running, cancelled);
        Check(!gate.IsReady && !pipeline.LateCommit && pipeline.Cleaned, "Suspend allowed late output or skipped cleanup.");
    }
    private static async Task StopWaits()
    {
        var pipeline = new PausedPipeline { PauseCleanup = true }; var coordinator = new SessionCoordinator();
        var running = coordinator.RunAsync(pipeline); await pipeline.Started.Task;
        var stopped = coordinator.CancelAsync(); pipeline.Release.SetResult(); await pipeline.CleanupStarted.Task;
        Check(!stopped.IsCompleted, "Shutdown stopped waiting before cleanup.");
        pipeline.CleanupRelease.SetResult(); await Task.WhenAll(stopped, running);
        Check(coordinator.Snapshot.State == SessionState.Idle, "Coordinator still active.");
    }
    private static Task AbandonedInstance()
    {
        var name = "Local\\Bunny.Tests.Abandoned." + Guid.NewGuid().ToString("N");
        using var keeper = new Mutex(false, name);
        var owner = new Thread(() => { using var mutex = new Mutex(false, name); mutex.WaitOne(); });
        owner.Start();
        Check(owner.Join(2000), "Mutex owner did not exit.");
        using var recovered = new SingleInstance(name);
        Check(recovered.IsPrimary, "Abandoned mutex was not recovered.");
        return Task.CompletedTask;
    }
    private sealed class Values : IStartupValueStore
    {
        public string? Value { get; set; }
        public bool Denied { get; init; }
        public int Writes { get; private set; }
        public string? Read() => Denied ? throw new UnauthorizedAccessException() : Value;
        public void Write(string? command) { if (Denied) throw new UnauthorizedAccessException(); Writes++; Value = command; }
    }
    private sealed class PausedPipeline : ISessionPipeline
    {
        public bool PauseCleanup { get; init; }
        public TaskCompletionSource Started { get; } = Signal();
        public TaskCompletionSource Release { get; } = Signal();
        public TaskCompletionSource CleanupStarted { get; } = Signal();
        public TaskCompletionSource CleanupRelease { get; } = Signal();
        public bool LateCommit { get; private set; }
        public bool Cleaned { get; private set; }
        public async Task RecordAsync(SessionContext context) { Started.SetResult(); await Release.Task; LateCommit = context.TryCommit(() => { }); }
        public Task TranscribeAsync(SessionContext context) => Task.CompletedTask;
        public Task FormatAsync(SessionContext context) => Task.CompletedTask;
        public void Deliver(SessionContext context) => throw new Exception("Cancelled output delivered.");
        public async Task CleanupCancelledAsync(SessionContext context) { CleanupStarted.SetResult(); if (PauseCleanup) await CleanupRelease.Task; Cleaned = true; }
    }
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Throws<T>(Action action) where T : Exception { try { action(); } catch (T) { return; } throw new Exception($"Expected {typeof(T).Name}."); }
}
