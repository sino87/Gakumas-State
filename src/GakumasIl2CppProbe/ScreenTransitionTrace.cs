using System.Text.Json;

namespace Doorstop;

public static partial class Entrypoint
{
    private sealed record TransitionSample(
        bool? IsLoadingActive, bool? IsHidingLoading, string? LoadingView,
        string? ScenePresenter, string? ScreenPresenter, int? InGameMode, int? HomePage, int? TowerFloor, bool? HasTowerCharacter);

    private static async Task TraceScreenTransitionsAsync(RuntimeFields fields)
    {
        var directory = GetProbeDirectory();
        if (directory is null || !File.Exists(Path.Combine(directory, "trace-screen-transitions")))
            return;

        await Task.Delay(TimeSpan.FromSeconds(4), readerLifetime.Token);
        try
        {
            using var stream = new FileStream(Path.Combine(directory, "screen-transitions.jsonl"),
                FileMode.Create, FileAccess.Write, FileShare.Read);
            using var writer = new StreamWriter(stream) { AutoFlush = true };
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(125));
            TransitionSample? previous = null;
            for (var changes = 0; changes < 2048 && !readerLifetime.IsStopping;)
            {
                while (transitionCallbacks.TryDequeue(out var callback))
                    writer.WriteLine(JsonSerializer.Serialize(callback));

                using (var access = readerLifetime.Enter())
                {
                    if (access is null)
                        return;
                    var thread = il2cpp_thread_current() == IntPtr.Zero ? il2cpp_thread_attach(fields.Domain) : IntPtr.Zero;
                    try
                    {
                        if (il2cpp_thread_current() != IntPtr.Zero)
                        {
                            var sample = ReadTransitionSample(fields.Scene);
                            if (sample != previous)
                            {
                                writer.WriteLine(JsonSerializer.Serialize(new { at = DateTimeOffset.UtcNow, sample }));
                                previous = sample;
                                changes++;
                            }
                        }
                    }
                    catch (Exception error)
                    {
                        writer.WriteLine(JsonSerializer.Serialize(new { at = DateTimeOffset.UtcNow, error = error.GetType().Name }));
                        return;
                    }
                    finally
                    {
                        if (thread != IntPtr.Zero)
                            il2cpp_thread_detach(thread);
                    }
                }

                await timer.WaitForNextTickAsync(readerLifetime.Token);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (OperationCanceledException) when (readerLifetime.IsStopping) { }
    }

    private static TransitionSample ReadTransitionSample(SceneFields fields)
    {
        var loading = ReadLoadingState(fields);
        var scene = ReadScenePresenter(fields);
        var scenePresenter = ReadObjectTypeName(scene);
        var inGameMode = scenePresenter == ScreenIds.ProduceScene
            ? ReadScalarField(scene, "<SceneType>k__BackingField") as int? : null;
        if (scene == IntPtr.Zero)
            return new(loading?.IsActive, loading?.IsHiding, loading?.View, null, null, null, null, null, null);

        var window = ReadWindowPath(scene, includeNavigationStack: false);
        var homePage = window.Presenter == ScreenIds.HomeTopScreen
            ? ReadScalarField(ReadObjectField(window.Current, "_pageGroup"), "<CurrentPageType>k__BackingField") as int? : null;
        int? towerFloor = null;
        bool? hasTowerCharacter = null;
        if (window.Presenter == ScreenIds.TowerBattleConfirmScreen)
        {
            var model = ReadObjectField(window.Current, "_model");
            towerFloor = ReadScalarField(model, "<LayerNumber>k__BackingField") as int?;
            hasTowerCharacter = ReadObjectField(model, "<Character>k__BackingField") != IntPtr.Zero;
        }
        else if (inGameMode == TowerMode && window.Presenter == ScreenIds.ExamScreen)
        {
            var model = ReadObjectField(window.Current, "_model");
            towerFloor = ReadScalarField(model, "<TowerFloor>k__BackingField") as int?;
            var parameter = ReadObjectGetter(window.Current, "get_Parameter");
            hasTowerCharacter = ReadScalarField(parameter, "<CharacterId>k__BackingField") is string { Length: > 0 };
        }

        return new(loading?.IsActive, loading?.IsHiding, loading?.View, scenePresenter, window.Presenter,
            inGameMode, homePage, towerFloor, hasTowerCharacter);
    }
}
