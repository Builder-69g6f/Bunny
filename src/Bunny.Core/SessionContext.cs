namespace Bunny.Core;

public sealed class SessionContext
{
    private readonly SessionCoordinator owner;

    internal SessionContext(SessionCoordinator owner, Guid id, CancellationToken cancellationToken)
    {
        this.owner = owner;
        Id = id;
        CancellationToken = cancellationToken;
    }

    public Guid Id { get; }
    public CancellationToken CancellationToken { get; }

    public bool TryCommit(Action action) => owner.TryCommit(this, action);

    public bool TryComplete(Action action) => owner.TryComplete(this, action);
}
