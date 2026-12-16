namespace GakumasGameState.Diagnostics;

public sealed class UiDumpClient(string installRoot)
{
    public Task<UiDumpResult> CaptureAsync(bool includeInactive = false, CancellationToken cancellationToken = default) =>
        new DiagnosticsClient(installRoot).CaptureUiAsync(includeInactive, cancellationToken);
}
