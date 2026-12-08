namespace Bunny.Core;

public enum SessionState
{
    Idle,
    Recording,
    Transcribing,
    Formatting,
    Delivering,
    Cancelling
}

public sealed record SessionSnapshot(Guid? SessionId, SessionState State, string? Error = null);
