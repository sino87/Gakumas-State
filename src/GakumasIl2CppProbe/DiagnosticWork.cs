using GakumasGameState.Diagnostics;

namespace Doorstop;

internal sealed class DiagnosticWork(DiagnosticRequest request)
{
    private int phase;
    private int cancelled;
    internal DiagnosticRequest Request { get; } = request;
    internal DiagnosticReply? Result;
    internal bool IsCancelled => Volatile.Read(ref cancelled) != 0 || DateTimeOffset.UtcNow >= Request.ExpiresAt;
    internal bool IsDone => Volatile.Read(ref phase) == 2;
    internal bool TryStart() => !IsCancelled && Interlocked.CompareExchange(ref phase, 1, 0) == 0;
    internal void Cancel()
    {
        Volatile.Write(ref cancelled, 1);
        Interlocked.CompareExchange(ref phase, 2, 0);
    }
    internal void Complete(DiagnosticReply result)
    {
        Result = result;
        Volatile.Write(ref phase, 2);
    }
}
