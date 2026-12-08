namespace Bunny.Infrastructure;

public sealed class SingleInstance : IDisposable
{
    private readonly Mutex mutex;
    private readonly bool owned;

    public SingleInstance(string name)
    {
        mutex = new Mutex(false, name);
        try
        {
            owned = mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            owned = true;
        }
    }

    public bool IsPrimary => owned;

    public void Dispose()
    {
        if (owned)
            mutex.ReleaseMutex();
        mutex.Dispose();
    }
}
