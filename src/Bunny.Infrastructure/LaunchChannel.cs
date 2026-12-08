using System.IO.Pipes;
namespace Bunny.Infrastructure;
public sealed class LaunchChannel : IDisposable
{
    private readonly CancellationTokenSource stop = new();
    private readonly Task listening;
    private readonly string name;
    public LaunchChannel(Action openSettings, string? name = null, Action? requestExit = null)
    {
        this.name = name ?? ProductionIdentity.PipeName;
        listening = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    using var pipe = new NamedPipeServerStream(this.name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await pipe.WaitForConnectionAsync(stop.Token).ConfigureAwait(false);
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token); timeout.CancelAfter(2000);
                    var message = new byte[1];
                    if (await pipe.ReadAsync(message, timeout.Token).ConfigureAwait(false) == 1)
                    { if (message[0] == 1) openSettings(); else if (message[0] == 2) requestExit?.Invoke(); }
                }
                catch (OperationCanceledException) { }
                catch (IOException) { if (!stop.IsCancellationRequested) await Task.Delay(100, stop.Token).ConfigureAwait(false); }
            }
        });
    }
    public static async Task<bool> NotifyAsync(string? name = null, byte command = 1)
    {
        for (var retry = 0; retry < 5; retry++)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", name ?? ProductionIdentity.PipeName, PipeDirection.Out, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.ConnectAsync(1000).ConfigureAwait(false);
                await pipe.WriteAsync(new byte[] { command }).ConfigureAwait(false); return true;
            }
            catch (Exception e) when (e is IOException or TimeoutException) { }
        }
        return false;
    }
    public void Dispose() { stop.Cancel(); _ = listening.ContinueWith(_ => stop.Dispose(), TaskScheduler.Default); }
}
