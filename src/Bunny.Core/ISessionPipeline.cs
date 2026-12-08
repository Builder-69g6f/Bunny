namespace Bunny.Core;

public interface ISessionPipeline
{
    Task RecordAsync(SessionContext context);
    Task TranscribeAsync(SessionContext context);
    Task FormatAsync(SessionContext context);
    void Deliver(SessionContext context);
    Task DeliverAsync(SessionContext context)
    {
        if (!context.TryComplete(() => Deliver(context)))
            throw new OperationCanceledException(context.CancellationToken);
        return Task.CompletedTask;
    }
    Task CleanupCancelledAsync(SessionContext context);
}
