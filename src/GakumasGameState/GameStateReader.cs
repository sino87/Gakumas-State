using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;

namespace GakumasGameState;

public enum GameStateReadStatus
{
    NotRunning,
    Starting,
    Ready,
    ProbeUnavailable,
    Stale,
    ReadFailed,
    ProcessUnavailable,
    SceneUnavailable,
}

public sealed record GameStateReadResult(GameStateReadStatus Status, GameState? State = null)
{
    public DateTime? GameStartedAt { get; init; }
    public ScreenLoadingState? Loading { get; init; }
}

public sealed record ScreenLoadingState(bool IsActive, string? View, bool? IsHiding);

public enum ProbeConfigurationStatus
{
    Missing,
    Disabled,
    Invalid,
    AssemblyMissing,
    Configured,
    Unreadable,
}

public sealed record GameStateDiagnostics(
    GameStateReadStatus Status, DateTime? GameStartedAt, ProbeConfigurationStatus ProbeConfiguration,
    string? ProbeAssembly, string? SnapshotPath, DateTime? SnapshotUpdatedAt);

public sealed class GameStateReader(string installRoot)
{
    private const string SnapshotFile = "probe-result.json";
    private static readonly TimeSpan ReadFallbackInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxSampleAge = TimeSpan.FromSeconds(15);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly string installRoot = Path.GetFullPath(installRoot);

    public GameStateReadResult Read() => Read(out _);

    public GameStateDiagnostics Diagnose()
    {
        var result = Read(out var probe, inspectWhenStopped: true);
        var snapshot = probe.SnapshotPath is { } path ? new FileInfo(path) : null;
        return new(result.Status, result.GameStartedAt, probe.Status, probe.AssemblyPath, probe.SnapshotPath,
            snapshot is { Exists: true } ? snapshot.LastWriteTimeUtc : null);
    }

    public async IAsyncEnumerable<GameStateReadResult> WatchAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var updates = Channel.CreateBounded<bool>(1);
        var watchFailed = 0;
        FileSystemWatcher? watcher = null;
        string? watchedPath = null;

        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = Read(out var probe);
                var path = probe.SnapshotPath;
                if (Interlocked.Exchange(ref watchFailed, 0) != 0 ||
                    !string.Equals(path, watchedPath, StringComparison.OrdinalIgnoreCase))
                {
                    watcher?.Dispose();
                    watcher = path is null ? null : WatchSnapshot(path, () => updates.Writer.TryWrite(true), () =>
                    {
                        Interlocked.Exchange(ref watchFailed, 1);
                        updates.Writer.TryWrite(true);
                    });
                    watchedPath = watcher is null ? null : path;
                    if (watcher is not null)
                        result = Read();
                }

                yield return result;

                using var nextRead = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                nextRead.CancelAfter(ReadFallbackInterval);
                try { await updates.Reader.ReadAsync(nextRead.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { }
            }
        }
        finally { watcher?.Dispose(); }
    }

    private static FileSystemWatcher? WatchSnapshot(string path, Action onUpdate, Action onError)
    {
        FileSystemWatcher? watcher = null;
        try
        {
            watcher = new FileSystemWatcher(Path.GetDirectoryName(path)!, SnapshotFile)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
            };
            watcher.Created += (_, _) => onUpdate();
            watcher.Changed += (_, _) => onUpdate();
            watcher.Renamed += (_, _) => onUpdate();
            watcher.Error += (_, _) => onError();
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            watcher?.Dispose();
            return null;
        }
    }

    private GameStateReadResult Read(out ProbeInstallation probe, bool inspectWhenStopped = false)
    {
        var (gameStartedAt, accessFailed) = GameProcess.Find(Path.Combine(installRoot, "gakumas.exe"));
        probe = gameStartedAt is not null || inspectWhenStopped ? ReadProbeInstallation() : default;
        if (gameStartedAt is null)
            return new(accessFailed ? GameStateReadStatus.ProcessUnavailable : GameStateReadStatus.NotRunning);

        return ReadState(gameStartedAt.Value, probe) with { GameStartedAt = gameStartedAt };
    }

    private static GameStateReadResult ReadState(DateTime gameStartedAt, ProbeInstallation probe)
    {
        if (probe.Status == ProbeConfigurationStatus.Unreadable)
            return new(GameStateReadStatus.ReadFailed);
        if (probe.SnapshotPath is not { } path)
            return new(GameStateReadStatus.ProbeUnavailable);

        try
        {
            return ReadSample(path, gameStartedAt, DateTime.UtcNow);
        }
        catch (IOException) { return new(GameStateReadStatus.ReadFailed); }
        catch (UnauthorizedAccessException) { return new(GameStateReadStatus.ReadFailed); }
        catch (ArgumentException) { return new(GameStateReadStatus.ReadFailed); }
    }

    private ProbeInstallation ReadProbeInstallation()
    {
        var inGeneral = false;
        bool? enabled = null;
        string? targetAssembly = null;
        try
        {
            foreach (var rawLine in File.ReadLines(Path.Combine(installRoot, "doorstop_config.ini")))
            {
                var line = rawLine.Trim();
                if (line.StartsWith('['))
                {
                    inGeneral = line.Equals("[General]", StringComparison.OrdinalIgnoreCase);
                    continue;
                }

                var separator = line.IndexOf('=');
                if (!inGeneral || separator < 0)
                    continue;

                var key = line[..separator].Trim();
                var value = line[(separator + 1)..].Trim().Trim('"');
                if (key.Equals("enabled", StringComparison.OrdinalIgnoreCase))
                    enabled = bool.TryParse(value, out var parsed) ? parsed : null;
                if (key.Equals("target_assembly", StringComparison.OrdinalIgnoreCase))
                    targetAssembly = value;
            }

            if (enabled is false)
                return new(ProbeConfigurationStatus.Disabled);
            if (enabled is null || string.IsNullOrWhiteSpace(targetAssembly))
                return new(ProbeConfigurationStatus.Invalid);

            var assembly = Path.GetFullPath(targetAssembly, installRoot);
            return File.Exists(assembly) && Path.GetDirectoryName(assembly) is { } directory
                ? new(ProbeConfigurationStatus.Configured, assembly, Path.Combine(directory, SnapshotFile))
                : new(ProbeConfigurationStatus.AssemblyMissing, assembly);
        }
        catch (FileNotFoundException) { return new(ProbeConfigurationStatus.Missing); }
        catch (DirectoryNotFoundException) { return new(ProbeConfigurationStatus.Missing); }
        catch (IOException) { return new(ProbeConfigurationStatus.Unreadable); }
        catch (UnauthorizedAccessException) { return new(ProbeConfigurationStatus.Unreadable); }
        catch (ArgumentException) { return new(ProbeConfigurationStatus.Unreadable); }
    }

    private readonly record struct ProbeInstallation(
        ProbeConfigurationStatus Status, string? AssemblyPath = null, string? SnapshotPath = null);

    private static GameStateReadResult ReadSample(string path, DateTime gameStartedAt, DateTime now)
    {
        var waiting = now - gameStartedAt <= MaxSampleAge ? GameStateReadStatus.Starting : GameStateReadStatus.ProbeUnavailable;
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var writtenAt = File.GetLastWriteTimeUtc(stream.SafeFileHandle);
            if (writtenAt < gameStartedAt)
                return new(waiting);
            if (now - writtenAt > MaxSampleAge)
                return new(GameStateReadStatus.Stale);

            using var reader = new StreamReader(stream);
            var snapshot = JsonSerializer.Deserialize<ProbeSnapshot>(reader.ReadToEnd(), JsonOptions);
            if (snapshot is null)
                return new(GameStateReadStatus.ReadFailed);

            if (snapshot is { SceneProbe: "ready", ScenePresenter.Length: > 0 })
            {
                var progress = snapshot is { Probe: "ready", InGameMode: InGameMode.Produce } && snapshot.Screen?.ExamReplay is null
                    ? snapshot.Progress
                    : null;
                return new(GameStateReadStatus.Ready, new GameState(snapshot.ScenePresenter, snapshot.Screen, progress, snapshot.Live?.ToPlayback())
                {
                    InGameMode = snapshot.InGameMode,
                    TopsProgress = snapshot.InGameMode == InGameMode.Refine && snapshot.Screen?.ExamReplay is null
                        ? snapshot.TopsProgress : null,
                }) { Loading = snapshot.Loading };
            }

            if (snapshot is { Probe: "ready", SceneProbe: "presenter_unavailable" })
                return new(GameStateReadStatus.SceneUnavailable) { Loading = snapshot.Loading };

            var initializing = snapshot.Probe == "runtime_ready" ||
                snapshot.SceneProbe == "presenter_unavailable";
            return new(initializing ? GameStateReadStatus.Starting : GameStateReadStatus.ProbeUnavailable) { Loading = snapshot.Loading };
        }
        catch (FileNotFoundException) { return new(waiting); }
        catch (DirectoryNotFoundException) { return new(waiting); }
        catch (JsonException) { return new(GameStateReadStatus.ReadFailed); }
    }

    private sealed record ProbeSnapshot(
        string? Probe, string? SceneProbe, string? ScenePresenter, GameScreen? Screen, ProduceProgress? Progress,
        ProbeLivePlayback? Live, InGameMode? InGameMode, ScreenLoadingState? Loading, TopsProgress? TopsProgress);

    private sealed record ProbeLivePlayback(string? MusicId, string? MasterTitle, string? MasterDisplayTitle, string? DisplayedTitle, string? CharacterId, string? CharacterName,
        bool? IsPaused, float? PositionSeconds, float? DurationSeconds, LiveOrigin? Origin, ProduceScenario? ProduceScenario)
    {
        public LivePlayback ToPlayback() => new(MusicId, MasterTitle, CharacterId, CharacterName, IsPaused)
        {
            MasterDisplayTitle = MasterDisplayTitle,
            DisplayedTitle = DisplayedTitle,
            PositionSeconds = PositionSeconds,
            DurationSeconds = DurationSeconds,
            Origin = Origin,
            ProduceScenario = ProduceScenario,
        };
    }
}
