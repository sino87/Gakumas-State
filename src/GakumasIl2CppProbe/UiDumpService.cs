using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using GakumasGameState.Diagnostics;

namespace Doorstop;

public static partial class Entrypoint
{
    private static UiDumpService? uiDump;

    private static void ConfigureUiDump(nint domain, nint module, SceneFields fields)
    {
        var directory = GetProbeDirectory();
        if (directory is null || !File.Exists(Path.Combine(directory, UiDumpProtocol.EnableFile)))
            return;
        uiDump = new(directory, domain, fields);
        try
        {
            var libraryPath = Path.Combine(directory, "dobby.dll");
            if (!File.Exists(libraryPath))
                throw new InvalidOperationException("ui_dump_dobby_missing");
            var library = NativeLibrary.Load(libraryPath);
            var prepare = Marshal.GetDelegateForFunctionPointer<PrepareHook>(NativeLibrary.GetExport(library, "DobbyPrepare"));
            var commit = Marshal.GetDelegateForFunctionPointer<CommitHook>(NativeLibrary.GetExport(library, "DobbyCommit"));
            RuntimeShutdown originalShutdown = null!;
            RuntimeShutdown shutdown = () =>
            {
                readerLifetime.Stop();
                originalShutdown();
            };
            var shutdownTarget = NativeLibrary.GetExport(module, "il2cpp_shutdown");
            if (prepare(shutdownTarget, Marshal.GetFunctionPointerForDelegate(shutdown), out var shutdownTrampoline) != 0 || shutdownTrampoline == 0)
                throw new InvalidOperationException("ui_dump_shutdown_hook_prepare_failed");
            originalShutdown = Marshal.GetDelegateForFunctionPointer<RuntimeShutdown>(shutdownTrampoline);
            transitionHooks.Add(shutdown);
            if (commit(shutdownTarget) != 0)
                throw new InvalidOperationException("ui_dump_shutdown_hook_commit_failed");

            _ = new UnityUiTree(domain, new(() => false));
            var core = FindImage(domain, "UnityEngine.CoreModule.dll");
            var type = core == 0 ? 0 : il2cpp_class_from_name(core, "UnityEngine", "UnitySynchronizationContext");
            var method = type == 0 ? 0 : il2cpp_class_get_method_from_name(type, "Exec", 0);
            var target = FindTransitionCallback(method, module);
            if (target == 0)
                throw new InvalidOperationException("ui_dump_main_thread_method_missing");
            InstanceMethod original = null!;
            InstanceMethod callback = (instance, runtimeMethod) =>
            {
                original(instance, runtimeMethod);
                uiDump.OnMainThread();
            };
            if (prepare(target, Marshal.GetFunctionPointerForDelegate(callback), out var trampoline) != 0 || trampoline == 0)
                throw new InvalidOperationException("ui_dump_hook_prepare_failed");
            original = Marshal.GetDelegateForFunctionPointer<InstanceMethod>(trampoline);
            transitionHooks.Add(callback);
            if (commit(target) != 0)
                throw new InvalidOperationException("ui_dump_hook_commit_failed");
            _ = Task.Run(uiDump.RunAsync);
        }
        catch (Exception error) when (error is not AccessViolationException)
        {
            uiDump.WriteAvailability("unavailable", error is InvalidOperationException ? error.Message : error.GetType().Name);
        }
    }

    private sealed class UiDumpService(string directory, nint domain, SceneFields fields)
    {
        private readonly Guid sessionId = Guid.NewGuid();
        private readonly DateTimeOffset processStartedAt = Process.GetCurrentProcess().StartTime.ToUniversalTime();
        private UiDumpWork? pending;
        private uint threadId;
        private uint windowThreadId;
        private long callbackCount;
        private long lastCallbackTicks;

        internal void OnMainThread()
        {
            if (readerLifetime.IsStopping)
                return;
            var current = GetCurrentThreadId();
            if (current != Volatile.Read(ref windowThreadId) || il2cpp_thread_current() == 0)
                return;
            Volatile.Write(ref threadId, current);
            Interlocked.Increment(ref callbackCount);
            Volatile.Write(ref lastCallbackTicks, DateTimeOffset.UtcNow.UtcTicks);
            var work = Volatile.Read(ref pending);
            if (work is null || !work.TryStart())
                return;
            using var access = readerLifetime.Enter();
            if (access is null)
            {
                work.Cancel();
                return;
            }
            var at = DateTimeOffset.UtcNow;
            var elapsed = Stopwatch.StartNew();
            var capture = new UiDumpTraversal(() => work.IsCancelled);
            UiDumpContext? before = null;
            UiDumpContext? after = null;
            var changed = false;
            var status = "complete";
            try
            {
                before = ReadUiDumpContext(fields);
                capture.Capture(new UnityUiTree(domain, capture), work.Request.IncludeInactive);
                after = ReadUiDumpContext(fields);
                changed = !UiDumpContextEquals(before, after);
                if (changed)
                    capture.AddIssue("capture", "context_changed");
                status = capture.IsCancelled ? "cancelled" : capture.Issues.Count > 0 ? "partial" : "complete";
            }
            catch (Exception error) when (error is not AccessViolationException)
            {
                capture.AddIssue("capture", error is InvalidOperationException ? error.Message : error.GetType().Name);
                status = "failed";
            }
            work.Complete(new(work.Request.RequestId, sessionId, status, at, DateTimeOffset.UtcNow,
                elapsed.Elapsed.TotalMilliseconds, current, Volatile.Read(ref windowThreadId), before, after,
                changed, capture.Nodes, capture.Issues)
            {
                Limits = new(UiDumpTraversal.MaxNodes, UiDumpTraversal.MaxDepth, UiDumpTraversal.MaxComponents,
                    UiDumpTraversal.MaxTextCharacters, UiDumpTraversal.MaxTotalTextCharacters, UiDumpTraversal.MaxCaptureMilliseconds),
            });
        }

        internal async Task RunAsync()
        {
            var requestPath = Path.Combine(directory, UiDumpProtocol.RequestFile);
            var previousRequest = Guid.Empty;
            string? previousStatus = null;
            var operation = "poll";
            var lastWaitingReport = 0L;
            try
            {
                using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
                do
                {
                    if (!File.Exists(Path.Combine(directory, UiDumpProtocol.EnableFile)))
                    {
                        Volatile.Read(ref pending)?.Cancel();
                        WriteAvailability("disabled");
                        return;
                    }
                    if (Volatile.Read(ref windowThreadId) == 0)
                        Volatile.Write(ref windowThreadId, FindUnityWindowThread());
                    var status = Volatile.Read(ref threadId) != 0 ? "ready" : "starting";
                    if (status != previousStatus)
                    {
                        WriteAvailability(status);
                        previousStatus = status;
                    }

                    var work = Volatile.Read(ref pending);
                    if (work is not null)
                    {
                        if (work.IsCancelled || !File.Exists(requestPath))
                            work.Cancel();
                        if (!work.IsDone)
                        {
                            if (Environment.TickCount64 - lastWaitingReport >= 1000)
                            {
                                WriteAvailability(status);
                                lastWaitingReport = Environment.TickCount64;
                            }
                            continue;
                        }
                        if (work.Result is { } result)
                        {
                            operation = "write_result";
                            UiDumpProtocol.Write(Path.Combine(directory, UiDumpProtocol.ResultFile), result);
                        }
                        Volatile.Write(ref pending, null);
                    }
                    if (status != "ready" || !File.Exists(requestPath))
                        continue;
                    UiDumpRequest? request;
                    operation = "read_request";
                    try { request = UiDumpProtocol.ReadRequest(requestPath); }
                    catch (JsonException) { continue; }
                    if (request is null || request.RequestId == Guid.Empty || request.RequestId == previousRequest ||
                        request.SessionId != sessionId || request.ExpiresAt <= DateTimeOffset.UtcNow ||
                        request.ExpiresAt > DateTimeOffset.UtcNow.AddSeconds(15))
                        continue;
                    previousRequest = request.RequestId;
                    Volatile.Write(ref pending, new(request));
                }
                while (await timer.WaitForNextTickAsync(readerLifetime.Token).ConfigureAwait(false));
            }
            catch (OperationCanceledException) when (readerLifetime.IsStopping)
            {
                Volatile.Read(ref pending)?.Cancel();
                WriteAvailability("stopping");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                Volatile.Read(ref pending)?.Cancel();
                WriteAvailability("unavailable", operation + ":" + error.GetType().Name + ":" + error.Message);
            }
        }

        internal void WriteAvailability(string status, string? error = null)
        {
            try
            {
                UiDumpProtocol.Write(Path.Combine(directory, UiDumpProtocol.AvailabilityFile),
                    new UiDumpAvailability(sessionId, Environment.ProcessId, processStartedAt, status, error,
                        Volatile.Read(ref threadId), Volatile.Read(ref windowThreadId),
                        Volatile.Read(ref lastCallbackTicks) is var ticks && ticks != 0 ? new DateTimeOffset(ticks, TimeSpan.Zero) : null,
                        Volatile.Read(ref callbackCount), Volatile.Read(ref pending)?.Request.RequestId));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static uint FindUnityWindowThread()
    {
        uint thread = 0;
        EnumWindows((window, _) =>
        {
            var candidate = GetWindowThreadProcessId(window, out var process);
            if (process != Environment.ProcessId)
                return true;
            var name = new StringBuilder(64);
            _ = GetClassNameW(window, name, name.Capacity);
            if (name.ToString() != "UnityWndClass")
                return true;
            thread = candidate;
            return false;
        }, 0);
        return thread;
    }

    private delegate bool EnumWindowCallback(nint window, nint data);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void RuntimeShutdown();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowCallback callback, nint data);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetClassNameW(nint window, StringBuilder name, int maxCount);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern uint GetCurrentThreadId();
}
