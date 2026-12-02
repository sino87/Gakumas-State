namespace GakumasGameState.Diagnostics;

public sealed class UiDumpClient(string installRoot)
{
    public async Task<UiDumpResult> CaptureAsync(bool includeInactive = false, CancellationToken cancellationToken = default)
    {
        var source = new GameStateReader(installRoot);
        var diagnostics = source.Diagnose();
        if (diagnostics.GameStartedAt is not { } gameStartedAt || diagnostics.ProbeAssembly is not { } assembly)
            throw new InvalidOperationException("ui_dump_reader_unavailable");
        var directory = Path.GetDirectoryName(assembly)!;
        if (!File.Exists(Path.Combine(directory, UiDumpProtocol.EnableFile)))
            throw new InvalidOperationException("ui_dump_disabled");

        var availabilityPath = Path.Combine(directory, UiDumpProtocol.AvailabilityFile);
        if (!File.Exists(availabilityPath))
            throw new InvalidOperationException("ui_dump_restart_required");
        var availability = UiDumpProtocol.Read<UiDumpAvailability>(availabilityPath, 4096);
        if (availability is null || availability.ProcessStartedAt.UtcDateTime != gameStartedAt.ToUniversalTime())
            throw new InvalidOperationException("ui_dump_restart_required");
        if (availability.Status != "ready")
            throw new InvalidOperationException(availability.Error ?? "ui_dump_main_thread_not_ready");

        using var gate = OpenGate(Path.Combine(directory, UiDumpProtocol.LockFile));
        var requestPath = Path.Combine(directory, UiDumpProtocol.RequestFile);
        var resultPath = Path.Combine(directory, UiDumpProtocol.ResultFile);
        var request = new UiDumpRequest(Guid.NewGuid(), availability.SessionId, DateTimeOffset.UtcNow.AddSeconds(10), includeInactive);
        cancellationToken.ThrowIfCancellationRequested();
        UiDumpProtocol.Write(requestPath, request);
        try
        {
            while (DateTimeOffset.UtcNow < request.ExpiresAt)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (File.Exists(resultPath))
                {
                    var result = UiDumpProtocol.Read<UiDumpResult>(resultPath, 16 * 1024 * 1024);
                    if (result?.RequestId == request.RequestId && result.SessionId == request.SessionId)
                        return result;
                }
                if (source.Diagnose().GameStartedAt != gameStartedAt)
                    throw new InvalidOperationException("ui_dump_game_session_changed");
                var current = UiDumpProtocol.Read<UiDumpAvailability>(availabilityPath, 4096);
                if (current?.SessionId != request.SessionId)
                    throw new InvalidOperationException("ui_dump_game_session_changed");
                if (current.Status != "ready")
                    throw new InvalidOperationException(current.Error ?? "ui_dump_main_thread_not_ready");
                await Task.Delay(100, cancellationToken).ConfigureAwait(false);
            }
            throw new TimeoutException("ui_dump_timeout");
        }
        finally { File.Delete(requestPath); }
    }

    private static FileStream OpenGate(string path)
    {
        try { return File.Open(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException error) when ((error.HResult & 0xffff) is 32 or 33)
        {
            throw new InvalidOperationException("ui_dump_busy", error);
        }
    }
}
