namespace GakumasGameState.Diagnostics;

public sealed class DiagnosticsClient(string installRoot)
{
    public DiagnosticStatus Status() => Locate().Status;

    public Task<DiagnosticStatus> StartAsync(CancellationToken cancellationToken = default) => SetEnabledAsync(true, cancellationToken);
    public Task<DiagnosticStatus> StopAsync(CancellationToken cancellationToken = default) => SetEnabledAsync(false, cancellationToken);

    public async Task<InspectionResult> InspectAsync(InspectionQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        query.Validate();
        var reply = await RequestAsync("inspect", query, false, cancellationToken).ConfigureAwait(false);
        return reply.Inspection ?? throw new InvalidOperationException(reply.Error ?? "diagnostics_result_missing");
    }

    internal async Task<UiDumpResult> CaptureUiAsync(bool includeInactive, CancellationToken cancellationToken)
    {
        var reply = await RequestAsync("ui", null, includeInactive, cancellationToken).ConfigureAwait(false);
        return reply.Ui ?? throw new InvalidOperationException(reply.Error ?? "diagnostics_result_missing");
    }

    private async Task<DiagnosticStatus> SetEnabledAsync(bool enabled, CancellationToken cancellationToken)
    {
        var location = Locate();
        using var gate = OpenGate(Path.Combine(location.Directory, DiagnosticProtocol.ControlLockFile));
        var control = new DiagnosticControl(Guid.NewGuid(), location.Status.SessionId, DateTimeOffset.UtcNow.AddSeconds(10), enabled);
        var path = Path.Combine(location.Directory, DiagnosticProtocol.ControlFile);
        cancellationToken.ThrowIfCancellationRequested();
        DiagnosticProtocol.Write(path, control);
        try
        {
            while (DateTimeOffset.UtcNow < control.ExpiresAt)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var current = ReadCurrent(location);
                if (current.ControlId == control.ControlId && current.Status != "starting")
                {
                    if (current.Status != (enabled ? "ready" : "disabled"))
                        throw new InvalidOperationException(current.Error ?? "diagnostics_unavailable");
                    return current;
                }
                await Task.Delay(50, cancellationToken).ConfigureAwait(false);
            }
            throw new TimeoutException("diagnostics_timeout");
        }
        finally { File.Delete(path); }
    }

    private async Task<DiagnosticReply> RequestAsync(string kind, InspectionQuery? query, bool inactive, CancellationToken cancellationToken)
    {
        var location = Locate();
        if (location.Status.Status != "ready")
            throw new InvalidOperationException(location.Status.Error ?? "diagnostics_disabled");
        using var gate = OpenGate(Path.Combine(location.Directory, DiagnosticProtocol.LockFile));
        var request = new DiagnosticRequest(Guid.NewGuid(), location.Status.SessionId, location.Status.ActivationId,
            DateTimeOffset.UtcNow.AddSeconds(10), kind, query, inactive);
        var path = Path.Combine(location.Directory, DiagnosticProtocol.RequestFile);
        var resultPath = Path.Combine(location.Directory, DiagnosticProtocol.ResultFile);
        cancellationToken.ThrowIfCancellationRequested();
        DiagnosticProtocol.Write(path, request);
        try
        {
            while (DateTimeOffset.UtcNow < request.ExpiresAt)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var status = ReadCurrent(location);
                if (status.Status != "ready" || status.ActivationId != request.ActivationId)
                    throw new InvalidOperationException(status.Error ?? "diagnostics_disabled");
                if (File.Exists(resultPath))
                {
                    var result = DiagnosticProtocol.Read<DiagnosticReply>(resultPath, 16 * 1024 * 1024);
                    if (result?.RequestId == request.RequestId && result.SessionId == request.SessionId && result.ActivationId == request.ActivationId)
                        return result;
                }
                await Task.Delay(50, cancellationToken).ConfigureAwait(false);
            }
            throw new TimeoutException("diagnostics_timeout");
        }
        finally { File.Delete(path); }
    }

    private sealed record Location(string Directory, DateTime StartedAt, Guid SessionId, DiagnosticStatus Status);

    private Location Locate()
    {
        var source = new GameStateReader(installRoot).Diagnose();
        if (source.GameStartedAt is not { } started || source.ProbeAssembly is not { } assembly)
            throw new InvalidOperationException("diagnostics_reader_unavailable");
        var directory = Path.GetDirectoryName(assembly)!;
        var path = Path.Combine(directory, DiagnosticProtocol.StatusFile);
        if (!File.Exists(path))
            throw new InvalidOperationException("diagnostics_host_unavailable");
        var status = DiagnosticProtocol.Read<DiagnosticStatus>(path, 4096);
        if (status is null || status.SessionId == Guid.Empty || status.ProcessStartedAt.UtcDateTime != started.ToUniversalTime())
            throw new InvalidOperationException("diagnostics_host_unavailable");
        return new(directory, started, status.SessionId, status);
    }

    private DiagnosticStatus ReadCurrent(Location location)
    {
        var current = Locate();
        if (current.StartedAt != location.StartedAt || current.SessionId != location.SessionId || current.Directory != location.Directory)
            throw new InvalidOperationException("diagnostics_game_session_changed");
        return current.Status;
    }

    private static FileStream OpenGate(string path)
    {
        try { return File.Open(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException error) when ((error.HResult & 0xffff) is 32 or 33)
        {
            throw new InvalidOperationException("diagnostics_busy", error);
        }
    }
}
