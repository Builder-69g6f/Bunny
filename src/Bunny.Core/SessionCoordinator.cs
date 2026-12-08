namespace Bunny.Core;

public sealed class SessionCoordinator
{
    private readonly object gate = new();
    private readonly IProgress<SessionSnapshot>? progress;
    private SessionContext? active;
    private CancellationTokenSource? cancellation;
    private TaskCompletionSource? finished;
    private bool finishing;
    private SessionSnapshot snapshot = new(null, SessionState.Idle);

    public SessionCoordinator(IProgress<SessionSnapshot>? progress = null)
    {
        this.progress = progress;
    }

    public SessionSnapshot Snapshot
    {
        get { lock (gate) return snapshot; }
    }

    public Task RunAsync(ISessionPipeline pipeline)
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        SessionContext context;
        TaskCompletionSource completion;
        lock (gate)
        {
            if (active is not null)
                throw new InvalidOperationException("A session is already active or cancelling.");
            cancellation = new CancellationTokenSource();
            context = new SessionContext(this, Guid.NewGuid(), cancellation.Token);
            active = context;
            completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            finished = completion;
            finishing = false;
            SetState(SessionState.Recording);
        }
        return ExecuteAsync(context, pipeline, completion);
    }

    public async Task CancelAsync()
    {
        Task completion;
        Task signal;
        lock (gate)
        {
            if (active is null)
                return;
            completion = finished!.Task;
            if (finishing)
            {
                signal = Task.CompletedTask;
            }
            else
            {
                SetState(SessionState.Cancelling);
                signal = cancellation!.CancelAsync();
            }
        }
        await Task.WhenAll(signal, completion).ConfigureAwait(false);
    }

    internal bool TryCommit(SessionContext context, Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        lock (gate)
        {
            if (!ReferenceEquals(active, context) || finishing || snapshot.State == SessionState.Cancelling ||
                context.CancellationToken.IsCancellationRequested)
                return false;
            action();
            return true;
        }
    }

    internal bool TryComplete(SessionContext context, Action action)
    {
        lock (gate)
        {
            if (!ReferenceEquals(active, context) || finishing || context.CancellationToken.IsCancellationRequested)
                return false;
            finishing = true;
            action();
            return true;
        }
    }

    private async Task ExecuteAsync(SessionContext context, ISessionPipeline pipeline, TaskCompletionSource completion)
    {
        Exception? failure = null;
        try
        {
            await pipeline.RecordAsync(context).ConfigureAwait(false);
            Advance(context, SessionState.Transcribing);
            await pipeline.TranscribeAsync(context).ConfigureAwait(false);
            Advance(context, SessionState.Formatting);
            await pipeline.FormatAsync(context).ConfigureAwait(false);
            Advance(context, SessionState.Delivering);
            await pipeline.DeliverAsync(context).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception error)
        {
            failure = error;
        }
        finally
        {
            CancellationTokenSource source;
            Task signal;
            bool cancelled;
            lock (gate)
            {
                source = cancellation!;
                finishing = true;
                cancelled = context.CancellationToken.IsCancellationRequested;
                signal = source.CancelAsync();
            }
            try
            {
                await signal.ConfigureAwait(false);
            }
            catch (Exception cleanupError)
            {
                failure = failure is null ? cleanupError : new AggregateException(failure, cleanupError);
            }
            if (cancelled)
            {
                try
                {
                    await pipeline.CleanupCancelledAsync(context).ConfigureAwait(false);
                }
                catch (Exception cleanupError)
                {
                    failure = failure is null ? cleanupError : new AggregateException(failure, cleanupError);
                }
            }
            lock (gate)
            {
                active = null;
                cancellation = null;
                finished = null;
                snapshot = new SessionSnapshot(null, SessionState.Idle, failure?.Message);
                progress?.Report(snapshot);
                completion.TrySetResult();
            }
            source.Dispose();
        }
        if (failure is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private void Advance(SessionContext context, SessionState next)
    {
        lock (gate)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (!ReferenceEquals(active, context))
                throw new InvalidOperationException("Session ownership changed.");
            SetState(next);
        }
    }

    private void SetState(SessionState state)
    {
        snapshot = new SessionSnapshot(active?.Id, state);
        progress?.Report(snapshot);
    }
}
