using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using GakumasGameState.Diagnostics;

namespace Doorstop;

public static partial class Entrypoint
{
    private static void ConfigureDiagnostics(nint domain, nint module, SceneFields fields)
    {
        if (GetProbeDirectory() is { } directory)
            _ = Task.Run(new DiagnosticsHost(directory, domain, module, fields).RunAsync);
    }

    private sealed class DiagnosticsHost(string directory, nint domain, nint module, SceneFields fields)
    {
        private readonly Guid sessionId = Guid.NewGuid();
        private readonly DateTimeOffset processStartedAt = Process.GetCurrentProcess().StartTime.ToUniversalTime();
        private DiagnosticWork? pending;
        private Guid activationId;
        private Guid? controlId;
        private string status = "disabled";
        private string? error;
        private bool hookInstalled;
        private string? hookFailure;
        private int enabled;
        private uint threadId;
        private uint windowThreadId;

        private void InstallHook()
        {
            if (hookFailure is not null)
                throw new InvalidOperationException(hookFailure);
            using var access = readerLifetime.Enter();
            if (access is null)
                throw new InvalidOperationException("diagnostics_stopping");
            var attached = il2cpp_thread_current() == 0 ? il2cpp_thread_attach(domain) : 0;
            if (il2cpp_thread_current() == 0)
                throw new InvalidOperationException("diagnostics_thread_unavailable");
            try
            {
                var core = FindImage(domain, "UnityEngine.CoreModule.dll");
                var type = core == 0 ? 0 : il2cpp_class_from_name(core, "UnityEngine", "UnitySynchronizationContext");
                var method = type == 0 ? 0 : il2cpp_class_get_method_from_name(type, "Exec", 0);
                var target = FindTransitionCallback(method, module);
                if (target == 0)
                    throw new InvalidOperationException("diagnostics_main_thread_method_missing");
                InstanceMethod original = null!;
                InstanceMethod callback = (instance, runtimeMethod) =>
                {
                    original(instance, runtimeMethod);
                    OnMainThread();
                };
                try
                {
                    nativeHooks.Install(target, callback,
                        trampoline => original = Marshal.GetDelegateForFunctionPointer<InstanceMethod>(trampoline));
                }
                catch (Exception failure)
                {
                    hookFailure = failure.Message;
                    throw;
                }
                hookInstalled = true;
            }
            finally
            {
                if (attached != 0)
                    il2cpp_thread_detach(attached);
            }
        }

        private void OnMainThread()
        {
            if (Volatile.Read(ref enabled) == 0)
                return;
            using var access = readerLifetime.TryEnter();
            if (access is null)
                return;
            var current = GetCurrentThreadId();
            if (current != Volatile.Read(ref windowThreadId) || il2cpp_thread_current() == 0)
                return;
            Volatile.Write(ref threadId, current);
            var work = Volatile.Read(ref pending);
            if (work is null || !work.TryStart())
                return;
            DiagnosticReply result;
            try
            {
                var request = work.Request;
                if (request.Kind == "ui")
                {
                    var at = DateTimeOffset.UtcNow;
                    var clock = Stopwatch.StartNew();
                    var capture = new UiDumpTraversal(() => work.IsCancelled);
                    var before = ReadUiDumpContext(fields);
                    capture.Capture(new UnityUiTree(domain, capture), request.IncludeInactive);
                    var after = ReadUiDumpContext(fields);
                    var changed = !UiDumpContextEquals(before, after);
                    if (changed)
                        capture.AddIssue("capture", "context_changed");
                    var state = capture.IsCancelled ? "cancelled" : capture.Issues.Count > 0 ? "partial" : "complete";
                    var ui = new UiDumpResult(request.RequestId, sessionId, state, at, DateTimeOffset.UtcNow,
                        clock.Elapsed.TotalMilliseconds, current, windowThreadId, before, after, changed, capture.Nodes, capture.Issues)
                    {
                        Limits = new(UiDumpTraversal.MaxNodes, UiDumpTraversal.MaxDepth, UiDumpTraversal.MaxComponents,
                            UiDumpTraversal.MaxTextCharacters, UiDumpTraversal.MaxTotalTextCharacters, UiDumpTraversal.MaxCaptureMilliseconds),
                    };
                    result = new(request.RequestId, sessionId, request.ActivationId, state, Ui: ui);
                }
                else
                {
                    var inspection = new ObjectInspector(domain, fields, () => work.IsCancelled)
                        .Capture(work.Request, current, windowThreadId);
                    result = new(request.RequestId, sessionId, request.ActivationId, inspection.Status, Inspection: inspection);
                }
            }
            catch (Exception failure) when (failure is not AccessViolationException)
            {
                result = new(work.Request.RequestId, sessionId, work.Request.ActivationId, "failed", Error: failure.Message);
            }
            work.Complete(result);
        }

        internal async Task RunAsync()
        {
            var previousRequest = Guid.Empty;
            DiagnosticControl? transition = null;
            var controlPath = Path.Combine(directory, DiagnosticProtocol.ControlFile);
            var requestPath = Path.Combine(directory, DiagnosticProtocol.RequestFile);
            WriteStatus();
            try
            {
                using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
                while (await timer.WaitForNextTickAsync(readerLifetime.Token).ConfigureAwait(false))
                {
                    try
                    {
                        var control = transition is null ? ReadRequest<DiagnosticControl>(controlPath) : null;
                        if (control is not null && control.ControlId != Guid.Empty && control.ControlId != controlId &&
                            control.SessionId == sessionId && ValidExpiry(control.ExpiresAt))
                        {
                            transition = control;
                            Volatile.Write(ref enabled, 0);
                            status = control.Enabled ? "starting" : "stopping";
                            Volatile.Read(ref pending)?.Cancel();
                            WriteStatus();
                        }
                        if (transition is not null)
                        {
                            var prior = Volatile.Read(ref pending);
                            if (prior is not null && !prior.IsDone)
                                continue;
                            controlId = transition.ControlId;
                            Volatile.Write(ref pending, null);
                            activationId = Guid.NewGuid();
                            error = null;
                            status = transition.Enabled ? "starting" : "disabled";
                            if (transition.Enabled)
                            {
                                Volatile.Write(ref threadId, 0);
                                try
                                {
                                    Volatile.Write(ref windowThreadId, FindUnityWindowThread());
                                    if (!hookInstalled)
                                        InstallHook();
                                    Volatile.Write(ref enabled, 1);
                                }
                                catch (Exception failure) when (failure is not AccessViolationException)
                                {
                                    status = "unavailable";
                                    error = failure.Message;
                                }
                            }
                            transition = null;
                            WriteStatus();
                        }
                        if (status == "starting")
                        {
                            if (Volatile.Read(ref windowThreadId) == 0)
                                Volatile.Write(ref windowThreadId, FindUnityWindowThread());
                            if (Volatile.Read(ref threadId) != 0)
                            {
                                status = "ready";
                                WriteStatus();
                            }
                        }
                        var work = Volatile.Read(ref pending);
                        if (work is not null)
                        {
                            if (work.IsCancelled || !File.Exists(requestPath))
                                work.Cancel();
                            if (!work.IsDone)
                                continue;
                            if (work.Result is { } result)
                                DiagnosticProtocol.Write(Path.Combine(directory, DiagnosticProtocol.ResultFile), result);
                            Volatile.Write(ref pending, null);
                            WriteStatus();
                        }
                        if (status != "ready")
                            continue;
                        var request = ReadRequest<DiagnosticRequest>(requestPath);
                        if (request is null || request.RequestId == Guid.Empty || request.RequestId == previousRequest ||
                            request.SessionId != sessionId || request.ActivationId != activationId || !ValidExpiry(request.ExpiresAt))
                            continue;
                        previousRequest = request.RequestId;
                        try
                        {
                            if (request.Kind is not ("inspect" or "ui") || (request.Kind == "inspect" && request.Query is null))
                                throw new ArgumentException("diagnostics_invalid_request");
                            request.Query?.Validate();
                        }
                        catch (ArgumentException failure)
                        {
                            DiagnosticProtocol.Write(Path.Combine(directory, DiagnosticProtocol.ResultFile),
                                new DiagnosticReply(request.RequestId, sessionId, activationId, "failed", Error: failure.Message));
                            continue;
                        }
                        Volatile.Write(ref pending, new(request));
                        WriteStatus();
                    }
                    catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { }
                }
            }
            catch (OperationCanceledException) when (readerLifetime.IsStopping) { }
            finally
            {
                Volatile.Write(ref enabled, 0);
                Volatile.Read(ref pending)?.Cancel();
                status = "stopping";
                WriteStatus();
            }
        }

        private static bool ValidExpiry(DateTimeOffset at) => at > DateTimeOffset.UtcNow && at <= DateTimeOffset.UtcNow.AddSeconds(15);

        private static T? ReadRequest<T>(string path)
        {
            try
            {
                using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (stream.Length > 65536)
                    throw new InvalidDataException("diagnostics_request_too_large");
                return JsonSerializer.Deserialize<T>(stream, DiagnosticProtocol.Json);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                return default;
            }
        }

        private void WriteStatus()
        {
            try
            {
                DiagnosticProtocol.Write(Path.Combine(directory, DiagnosticProtocol.StatusFile),
                    new DiagnosticStatus(sessionId, Environment.ProcessId, processStartedAt, status, activationId, controlId,
                        error, Volatile.Read(ref threadId), Volatile.Read(ref windowThreadId), Volatile.Read(ref pending)?.Request.RequestId));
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
