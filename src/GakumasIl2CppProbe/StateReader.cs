namespace Doorstop;

public static partial class Entrypoint
{
    private sealed record RuntimeFields(IntPtr Domain, SceneFields Scene, ProgressFields? Produce);

    private static readonly SemaphoreSlim stateRefresh = new(0, 1);
    private static readonly ReaderLifetime readerLifetime = new();

    private static async Task SampleStateAsync(RuntimeFields fields)
    {
        await Task.Delay(TimeSpan.FromSeconds(4), readerLifetime.Token);
        object? lastProduceScenario = null;
        while (!readerLifetime.IsStopping)
        {
            try
            {
                var sample = ReadState(fields, ref lastProduceScenario);
                if (readerLifetime.IsStopping)
                    return;
                Publish(sample);
            }
            catch (Exception error)
            {
                Publish(new { probe = "state_read_failed", error = error.GetType().Name });
                return;
            }

            await stateRefresh.WaitAsync(TimeSpan.FromSeconds(1), readerLifetime.Token);
        }
    }

    private static void RequestStateRefresh()
    {
        lock (stateRefresh)
        {
            if (stateRefresh.CurrentCount == 0)
                stateRefresh.Release();
        }
    }

    private static object ReadState(RuntimeFields fields, ref object? lastProduceScenario)
    {
        using var access = readerLifetime.Enter();
        if (access is null)
            return new { probe = "runtime_stopping" };
        var attachedThread = IntPtr.Zero;
        if (il2cpp_thread_current() == IntPtr.Zero)
        {
            attachedThread = il2cpp_thread_attach(fields.Domain);
            if (attachedThread == IntPtr.Zero)
                return new { probe = "sampling_thread_not_attached" };
        }

        try
        {
            var loading = ReadLoadingState(fields.Scene);
            var (sceneProbe, scenePresenter, screen, live, inGameMode, window, isExamReplay) =
                ReadScene(fields, lastProduceScenario);
            if (scenePresenter is not (null or ScreenIds.ProduceScene or ScreenIds.LiveScene) ||
                inGameMode is not (null or ProduceMode) || isExamReplay)
                lastProduceScenario = null;
            if (inGameMode != ProduceMode || isExamReplay)
            {
                var topsProgress = inGameMode == RefineMode && !isExamReplay ? ReadTopsProgress(fields.Scene, window) : null;
                return new { probe = "ready", sceneProbe, scenePresenter, screen, live, inGameMode, loading, topsProgress };
            }

            var (progress, probe, error) = ReadProduceProgress(fields.Produce, fields.Scene, window, ref lastProduceScenario);
            return new { probe, sceneProbe, scenePresenter, screen, live, inGameMode, loading, progress, error };
        }
        finally
        {
            if (attachedThread != IntPtr.Zero)
                il2cpp_thread_detach(attachedThread);
        }
    }
}
