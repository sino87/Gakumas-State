using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Doorstop;

public static partial class Entrypoint
{
    private const string LoadingHiddenCallback = "LoadingManager._HideImmediate";
    private const string HomePageShownCallback = "HomePageGroupPresenter.onPageShowed";
    private static readonly ConcurrentQueue<TransitionCallbackSample> transitionCallbacks = new();
    private static readonly List<Delegate> transitionHooks = new();
    private static int callbackCount;

    private sealed record TransitionCallbackSample(DateTimeOffset At, string Callback, string? Status, TransitionSample? Sample, int? Page);

    private static void ConfigureTransitionCallbacks(IntPtr gameImage, IntPtr gameModule, SceneFields fields)
    {
        var directory = GetProbeDirectory();
        if (directory is null)
            return;

        var trace = File.Exists(Path.Combine(directory, "trace-screen-transitions"));
        var refresh = File.Exists(Path.Combine(directory, "refresh-on-transition"));
        if (!trace && !refresh)
            return;

        var path = Path.Combine(directory, "dobby.dll");
        if (!File.Exists(path))
            return;

        try
        {
            var library = NativeLibrary.Load(path);
            var prepare = Marshal.GetDelegateForFunctionPointer<PrepareHook>(NativeLibrary.GetExport(library, "DobbyPrepare"));
            var commit = Marshal.GetDelegateForFunctionPointer<CommitHook>(NativeLibrary.GetExport(library, "DobbyCommit"));
            var loading = il2cpp_class_from_name(gameImage, "Campus.Common", "LoadingManager");
            if (refresh)
            {
                InstallVoid(LoadingHiddenCallback, loading, "_HideImmediate", () =>
                {
                    if (trace && CanTraceCallback())
                        RecordTransitionCallback(LoadingHiddenCallback, "refresh_requested");
                    RequestStateRefresh();
                });
            }
            else
            {
                var outGame = il2cpp_class_from_name(gameImage, "Campus.OutGame", "OutGameScenePresenter");
                var hideStateMachine = FindNestedType(loading, "<_HideAsync>d__");
                Trace("OutGameScenePresenter.OnNodeDidChange", outGame, "OnNodeDidChange");
                Trace("LoadingManager._HideAsync.MoveNext", hideStateMachine, "MoveNext");
                Trace(LoadingHiddenCallback, loading, "_HideImmediate");
            }

            var homePageShown = FindTransitionCallback(FindHomePageShownHandler(gameImage), gameModule);
            HomePageMethod homePageOriginal = null!;
            HomePageMethod homePageCallback = (instance, page, method) =>
            {
                homePageOriginal(instance, page, method);
                if (trace)
                    TraceTransitionCallback(HomePageShownCallback, fields, page);
                if (refresh)
                    RequestStateRefresh();
            };
            Install(HomePageShownCallback, homePageShown, homePageCallback,
                trampoline => homePageOriginal = Marshal.GetDelegateForFunctionPointer<HomePageMethod>(trampoline));

            var exam = il2cpp_class_from_name(gameImage, "Campus.InGame.Exam", "ExamScreenPresenter");
            ObserveExamTransition("InitializeAsync");
            ObserveExamTransition("NonBlockOpenInAsync");

            void ObserveExamTransition(string name)
            {
                var callbackName = $"ExamScreenPresenter.{name}.MoveNext";
                var stateMachine = FindNestedType(exam, $"<{name}>d__");
                InstallVoid(callbackName, stateMachine, "MoveNext", () =>
                {
                    if (trace)
                        TraceTransitionCallback(callbackName, fields);
                    if (refresh && IsTowerScene(fields))
                        RequestStateRefresh();
                });
            }

            void Trace(string name, IntPtr type, string method) =>
                InstallVoid(name, type, method, () => TraceTransitionCallback(name, fields));

            void InstallVoid(string name, IntPtr type, string method, Action afterReturn)
            {
                var declaration = type == IntPtr.Zero ? IntPtr.Zero : il2cpp_class_get_method_from_name(type, method, 0);
                var target = FindTransitionCallback(declaration, gameModule);
                InstanceMethod original = null!;
                InstanceMethod callback = (instance, runtimeMethod) =>
                {
                    original(instance, runtimeMethod);
                    afterReturn();
                };
                Install(name, target, callback, trampoline => original = Marshal.GetDelegateForFunctionPointer<InstanceMethod>(trampoline));
            }

            void Install(string name, IntPtr target, Delegate callback, Action<IntPtr> bindOriginal)
            {
                if (target == IntPtr.Zero)
                {
                    if (trace)
                        RecordTransitionCallback(name, "method_unavailable");
                    return;
                }

                var prepared = prepare(target, Marshal.GetFunctionPointerForDelegate(callback), out var trampoline);
                if (prepared != 0 || trampoline == IntPtr.Zero)
                {
                    if (trace)
                        RecordTransitionCallback(name, $"prepare_failed:{prepared}");
                    return;
                }

                bindOriginal(trampoline);
                transitionHooks.Add(callback);
                var committed = commit(target);
                if (trace)
                    RecordTransitionCallback(name, committed == 0 ? "installed" : $"commit_failed:{committed}");
            }
        }
        catch (Exception error)
        {
            if (trace)
                RecordTransitionCallback("setup", error.GetType().Name);
        }
    }

    private static IntPtr FindNestedType(IntPtr type, string prefix)
    {
        if (type == IntPtr.Zero)
            return IntPtr.Zero;

        var iterator = IntPtr.Zero;
        for (var nested = il2cpp_class_get_nested_types(type, ref iterator); nested != IntPtr.Zero;
            nested = il2cpp_class_get_nested_types(type, ref iterator))
        {
            if (Marshal.PtrToStringUTF8(il2cpp_class_get_name(nested))?.StartsWith(prefix, StringComparison.Ordinal) == true)
                return nested;
        }

        return IntPtr.Zero;
    }

    private static IntPtr FindHomePageShownHandler(IntPtr gameImage)
    {
        var homeTop = il2cpp_class_from_name(gameImage, "Campus.OutGame", "HomeTopScreenPresenter");
        var homePageType = il2cpp_class_from_name(gameImage, "Campus.OutGame", "HomePageType");
        if (homeTop == IntPtr.Zero || homePageType == IntPtr.Zero)
            return IntPtr.Zero;

        var underlying = il2cpp_class_enum_basetype(homePageType);
        if (underlying == IntPtr.Zero || (Il2CppTypeKind)il2cpp_type_get_type(underlying) != Il2CppTypeKind.Int32)
            return IntPtr.Zero;

        // The generated handler suffix can change between game builds.
        var candidate = IntPtr.Zero;
        var iterator = IntPtr.Zero;
        IntPtr method;
        while ((method = il2cpp_class_get_methods(homeTop, ref iterator)) != IntPtr.Zero)
        {
            if (Marshal.PtrToStringUTF8(il2cpp_method_get_name(method))?.StartsWith("<SetEvent>b__", StringComparison.Ordinal) != true ||
                il2cpp_method_get_param_count(method) != 1 ||
                il2cpp_class_from_type(il2cpp_method_get_param(method, 0)) != homePageType)
                continue;

            if (candidate != IntPtr.Zero)
                return IntPtr.Zero;
            candidate = method;
        }

        return candidate;
    }

    private static bool IsTowerScene(SceneFields fields)
    {
        var scene = ReadScenePresenter(fields);
        return ReadObjectTypeName(scene) == ScreenIds.ProduceScene &&
            ReadScalarField(scene, "<SceneType>k__BackingField") is TowerMode;
    }

    private static IntPtr FindTransitionCallback(IntPtr method, IntPtr gameModule)
    {
        if (method == IntPtr.Zero ||
            (il2cpp_method_get_flags(method, out _) & (uint)MethodAttributes.Static) != 0 ||
            (Il2CppTypeKind)il2cpp_type_get_type(il2cpp_method_get_return_type(method)) != Il2CppTypeKind.Void)
            return IntPtr.Zero;

        // The IL2CPP MethodInfo starts with the native method pointer.
        var address = Marshal.ReadIntPtr(method);
        const uint fromAddressWithoutRefCount = 0x6;
        return address != IntPtr.Zero && GetModuleHandleExW(fromAddressWithoutRefCount, address, out var module) && module == gameModule
            ? address : IntPtr.Zero;
    }

    private static void RecordTransitionCallback(string name, string? status, TransitionSample? sample = null,
        DateTimeOffset? at = null, int? page = null) => transitionCallbacks.Enqueue(new(at ?? DateTimeOffset.UtcNow, name, status, sample, page));

    private static bool CanTraceCallback() => Volatile.Read(ref callbackCount) < 2048 && Interlocked.Increment(ref callbackCount) <= 2048;

    private static void TraceTransitionCallback(string name, SceneFields fields, int? page = null)
    {
        using var access = readerLifetime.Enter();
        if (access is null)
            return;
        if (!CanTraceCallback())
            return;

        var at = DateTimeOffset.UtcNow;
        try
        {
            RecordTransitionCallback(name, null, ReadTransitionSample(fields), at, page);
        }
        catch (Exception error)
        {
            RecordTransitionCallback(name, error.GetType().Name, at: at, page: page);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void InstanceMethod(IntPtr instance, IntPtr method);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void HomePageMethod(IntPtr instance, int page, IntPtr method);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int PrepareHook(IntPtr target, IntPtr callback, out IntPtr original);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int CommitHook(IntPtr target);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_class_get_nested_types(IntPtr type, ref IntPtr iterator);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_class_from_type(IntPtr type);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetModuleHandleExW(uint flags, IntPtr address, out IntPtr module);
}
