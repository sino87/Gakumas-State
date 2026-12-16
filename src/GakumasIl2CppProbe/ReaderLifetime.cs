namespace Doorstop;

internal sealed class ReaderLifetime
{
    private readonly object gate = new();
    private readonly CancellationTokenSource cancellation = new();
    private int stopping;
    internal bool IsStopping => Volatile.Read(ref stopping) != 0;
    internal CancellationToken Token => cancellation.Token;

    internal IDisposable? Enter()
    {
        Monitor.Enter(gate);
        if (IsStopping)
        {
            Monitor.Exit(gate);
            return null;
        }
        return new ReadScope(gate);
    }

    internal void Stop()
    {
        if (Interlocked.Exchange(ref stopping, 1) == 0)
            cancellation.Cancel();
        lock (gate) { }
    }

    internal IDisposable? TryEnter()
    {
        if (!Monitor.TryEnter(gate))
            return null;
        if (IsStopping)
        {
            Monitor.Exit(gate);
            return null;
        }
        return new ReadScope(gate);
    }

    private sealed class ReadScope(object gate) : IDisposable
    {
        public void Dispose() => Monitor.Exit(gate);
    }
}
