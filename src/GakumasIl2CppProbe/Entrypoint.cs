using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Doorstop;

public static partial class Entrypoint
{
    private const string GameAssembly = "GameAssembly.dll";
    private const string CampusNamespace = "Campus.Common.User";
    private const string ManagerName = "UserDataManager";
    private static int started;
    private static string? lastSnapshot;
    private static long lastWrittenAt;

    public static void Start()
    {
        if (Interlocked.Exchange(ref started, 1) != 0)
            return;

        RuntimeFields? runtimeFields = null;
        try
        {
            Publish(InspectRuntime(out runtimeFields));
        }
        catch (Exception error)
        {
            Publish(new { probe = "inspection_failed", error = error.GetType().Name });
        }

        if (runtimeFields is not null)
        {
            _ = Task.Run(() => SampleStateAsync(runtimeFields));
            _ = Task.Run(() => TraceScreenTransitionsAsync(runtimeFields));
        }
    }

    private static object InspectRuntime(out RuntimeFields? runtimeFields)
    {
        runtimeFields = null;
        var module = GetModuleHandleW(GameAssembly);
        if (module == IntPtr.Zero)
            return new { probe = "module_not_loaded" };

        NativeLibrary.SetDllImportResolver(typeof(Entrypoint).Assembly,
            (name, _, _) => name == GameAssembly ? module : IntPtr.Zero);

        ConfigureRuntimeShutdown(module);
        using var access = readerLifetime.Enter();
        if (access is null)
            return new { probe = "runtime_stopping" };

        var domain = il2cpp_domain_get();
        if (domain == IntPtr.Zero)
            return new { probe = "domain_not_ready" };

        if (il2cpp_thread_current() == IntPtr.Zero)
            return new { probe = "bootstrap_thread_not_attached" };

        var gameImage = FindImage(domain, "Assembly-CSharp.dll");
        if (gameImage == IntPtr.Zero)
            return new { probe = "game_assembly_not_found" };

        var masterGetters = new MasterGetters(
            FindMasterGetter(gameImage, "get_CharacterMaster"),
            FindMasterGetter(gameImage, "get_MusicMaster"),
            FindMasterGetter(gameImage, "get_IdolCardMaster"),
            FindMasterGetter(gameImage, "get_SupportCardMaster"),
            FindMasterGetter(gameImage, "get_ProduceMaster"),
            FindMasterGetter(gameImage, "get_ProduceGroupMaster"),
            FindMasterGetter(gameImage, "get_TowerMaster"),
            FindMasterGetter(gameImage, "get_ProduceExamBattleNpcMobMaster"),
            FindMasterGetter(gameImage, "get_ProduceHighScoreMaster"));
        var sceneField = FindStaticField(gameImage, "Campus.Common", "AndroidBackKey", "<ScenePresenter>k__BackingField");
        var photographySceneField = FindStaticField(gameImage, "Campus.Photography", "PhotographyScenePresenter", "_instance");
        var screenLayerManager = FindStaticField(gameImage, "Campus.Common", "ScreenLayerManager", "_instance");
        var loadingManager = FindStaticField(gameImage, "Campus.Common", "LoadingManager", "_instance");
        var localizedTextLookup = FindLocalizedTextLookup(domain);
        var gashaInfoType = il2cpp_class_from_name(gameImage, "Campus.Common.Data", "IGashaInfo");
        var contestSlotType = il2cpp_class_from_name(gameImage, "Campus.Common.Data", "PvpRateSlot");
        var userMemoryType = il2cpp_class_from_name(gameImage, "Campus.Common.Data", "IUserMemory");
        var contestManagerType = il2cpp_class_from_name(gameImage, "Campus.InGame", "ContestManager");
        var produceInfoType = il2cpp_class_from_name(gameImage, "Campus.Common.Produce", "IProduceInfo");
        var userCardInfoType = il2cpp_class_from_name(gameImage, "Campus.Common.Data", "IUserCardInfo");
        var produceAuditionNameLookup = FindProduceAuditionNameLookup(gameImage, "GetAuditionStepName", 4);
        var produceAuditionHeaderLookup = FindProduceAuditionNameLookup(gameImage, "GetHeaderAuditionStepText", 3);
        var scene = new SceneFields(sceneField, photographySceneField, screenLayerManager, loadingManager,
            localizedTextLookup, masterGetters, gashaInfoType, contestSlotType, userMemoryType, contestManagerType, produceInfoType, userCardInfoType,
            produceAuditionNameLookup, produceAuditionHeaderLookup,
            FindStaticField(gameImage, CampusNamespace, ManagerName, "_instance"));
        var progress = FindProgressFields(gameImage);
        runtimeFields = new RuntimeFields(domain, scene, progress);
        ConfigureTransitionCallbacks(gameImage, module, scene);
        ConfigureDiagnostics(domain, module, scene);

        return new
        {
            probe = "runtime_ready",
            hasProgressFields = progress is not null,
            hasSceneField = sceneField != IntPtr.Zero,
        };
    }

    private static IntPtr FindImage(IntPtr domain, string imageName)
    {
        var assemblies = il2cpp_domain_get_assemblies(domain, out var count);
        if (assemblies == IntPtr.Zero || count > 4096)
            return IntPtr.Zero;

        for (var index = 0; index < (int)count; index++)
        {
            var assembly = Marshal.ReadIntPtr(assemblies, index * IntPtr.Size);
            if (assembly == IntPtr.Zero)
                continue;

            var image = il2cpp_assembly_get_image(assembly);
            if (image != IntPtr.Zero && Marshal.PtrToStringUTF8(il2cpp_image_get_name(image)) == imageName)
                return image;
        }

        return IntPtr.Zero;
    }

    private static void Publish(object result)
    {
        var value = JsonSerializer.Serialize(result);
        var now = Environment.TickCount64;
        if (value == lastSnapshot && now - lastWrittenAt < 5000)
            return;

        if (SaveDiagnostic(value))
        {
            lastSnapshot = value;
            lastWrittenAt = now;
        }
    }

    private static string? GetProbeDirectory()
    {
        var assemblyPath = Environment.GetEnvironmentVariable("DOORSTOP_INVOKE_DLL_PATH");
        return string.IsNullOrEmpty(assemblyPath) ? null : Path.GetDirectoryName(Path.GetFullPath(assemblyPath));
    }

    private static bool SaveDiagnostic(string snapshot)
    {
        try
        {
            var directory = GetProbeDirectory();
            if (directory is null)
                return false;

            var resultPath = Path.Combine(directory, "probe-result.json");
            var pendingPath = resultPath + ".tmp";
            File.WriteAllText(pendingPath, snapshot + "\n", Encoding.UTF8);
            File.Move(pendingPath, resultPath, overwrite: true);
            return true;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return false;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr GetModuleHandleW(string moduleName);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_domain_get();

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_thread_current();

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_domain_get_assemblies(IntPtr domain, out nuint count);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_assembly_get_image(IntPtr assembly);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_image_get_name(IntPtr image);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_class_from_name(IntPtr image, string @namespace, string name);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_class_get_parent(IntPtr type);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_class_get_name(IntPtr type);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_class_get_namespace(IntPtr type);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_class_get_method_from_name(IntPtr type, string name, int argumentCount);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern uint il2cpp_method_get_flags(IntPtr method, out uint implementationFlags);
}
