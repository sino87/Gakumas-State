using System.Runtime.InteropServices;

namespace Doorstop;

public static partial class Entrypoint
{
    private static NativeHooks nativeHooks = null!;

    private static void ConfigureRuntimeShutdown(nint module)
    {
        var directory = GetProbeDirectory() ?? throw new InvalidOperationException("probe_directory_missing");
        nativeHooks = new(NativeLibrary.Load(Path.Combine(directory, "dobby.dll")));
        RuntimeShutdown original = null!;
        RuntimeShutdown callback = () =>
        {
            readerLifetime.Stop();
            original();
        };
        nativeHooks.Install(NativeLibrary.GetExport(module, "il2cpp_shutdown"), callback,
            trampoline => original = Marshal.GetDelegateForFunctionPointer<RuntimeShutdown>(trampoline));
    }

    private sealed class NativeHooks(nint library)
    {
        internal readonly PrepareHook Prepare = Marshal.GetDelegateForFunctionPointer<PrepareHook>(NativeLibrary.GetExport(library, "DobbyPrepare"));
        internal readonly CommitHook Commit = Marshal.GetDelegateForFunctionPointer<CommitHook>(NativeLibrary.GetExport(library, "DobbyCommit"));
        private readonly List<Delegate> callbacks = new();

        internal void Retain(Delegate callback) => callbacks.Add(callback);

        internal void Install(nint target, Delegate callback, Action<nint> bindOriginal)
        {
            var result = Prepare(target, Marshal.GetFunctionPointerForDelegate(callback), out var trampoline);
            if (result != 0 || trampoline == 0)
                throw new InvalidOperationException($"hook_prepare_failed:{result}");
            bindOriginal(trampoline);
            Retain(callback);
            result = Commit(target);
            if (result != 0)
                throw new InvalidOperationException($"hook_commit_failed:{result}");
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void RuntimeShutdown();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int PrepareHook(nint target, nint callback, out nint original);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int CommitHook(nint target);
}
