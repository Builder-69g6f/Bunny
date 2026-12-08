namespace Bunny.Core;

public enum LifecycleSignal { Suspend, Resume, Lock, Unlock, Stop }

public sealed class LifecycleGate
{
    private readonly object gate = new();
    private bool suspended;
    private bool locked;
    private bool stopping;
    private bool recovering;
    private long revision;

    public bool IsReady { get { lock (gate) return !suspended && !locked && !stopping && !recovering; } }

    public long Signal(LifecycleSignal signal)
    {
        lock (gate)
        {
            if (stopping) return revision;
            switch (signal)
            {
                case LifecycleSignal.Suspend: suspended = true; break;
                case LifecycleSignal.Resume: suspended = false; break;
                case LifecycleSignal.Lock: locked = true; break;
                case LifecycleSignal.Unlock: locked = false; break;
                case LifecycleSignal.Stop: stopping = true; break;
                default: throw new ArgumentOutOfRangeException(nameof(signal));
            }
            recovering = true;
            return ++revision;
        }
    }

    public bool CanRecover(long ticket)
    {
        lock (gate) return ticket == revision && !suspended && !locked && !stopping;
    }

    public bool CompleteRecovery(long ticket)
    {
        lock (gate)
        {
            if (ticket != revision || suspended || locked || stopping) return false;
            recovering = false;
            return true;
        }
    }
}
