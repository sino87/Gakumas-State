using System.Runtime.InteropServices;

namespace Doorstop;

public static partial class Entrypoint
{
    private const int ProduceMode = 0;
    private const int ContestMode = 1;
    private const int SeminarMode = 2;
    private const int TowerMode = 3;
    private const int RefineMode = 7;

    private sealed record SceneFields(
        IntPtr Presenter, IntPtr PhotographyPresenter, IntPtr ScreenLayerManager, IntPtr LoadingManager,
        IntPtr LocalizedTextLookup, MasterGetters Masters,
        IntPtr GashaInfoType, IntPtr ContestSlotType, IntPtr UserMemoryType,
        IntPtr ContestManagerType, IntPtr ProduceInfoType, IntPtr UserCardInfoType,
        IntPtr ProduceAuditionNameLookup, IntPtr ProduceAuditionHeaderLookup, IntPtr UserDataManager);

    private sealed record LoadingSample(bool IsActive, string? View, bool? IsHiding);

    private readonly record struct ExamParameter(IntPtr Instance, bool? IsReplay);

    private static ExamParameter? ReadExamParameter(IntPtr presenter)
    {
        var parameter = ReadObjectGetter(presenter, "get_Parameter");
        return ReadObjectTypeName(parameter) == "Campus.InGame.Exam.ExamParameterModel"
            ? new(parameter, ReadScalarGetter(parameter, "get_IsReplay") as bool?) : null;
    }

    private static LoadingSample? ReadLoadingState(SceneFields fields)
    {
        var manager = fields.LoadingManager == IntPtr.Zero
            ? IntPtr.Zero : il2cpp_field_get_value_object(fields.LoadingManager, IntPtr.Zero);
        if (ReadObjectTypeName(manager) != "Campus.Common.LoadingManager" ||
            ReadScalarGetter(manager, "get_IsActive") is not bool isActive)
            return null;

        return new(isActive, ReadObjectTypeName(ReadObjectField(manager, "_currentLoading")),
            ReadScalarField(manager, "_isHiding") as bool?);
    }

    private static IntPtr FindStaticField(IntPtr gameImage, string namespaceName, string className, string fieldName)
    {
        var type = il2cpp_class_from_name(gameImage, namespaceName, className);
        if (type == IntPtr.Zero)
            return IntPtr.Zero;

        var field = il2cpp_class_get_field_from_name(type, fieldName);
        return field != IntPtr.Zero && IsStatic(field) ? field : IntPtr.Zero;
    }

    private static IntPtr ReadScenePresenter(SceneFields fields)
    {
        var presenter = fields.Presenter == IntPtr.Zero ? IntPtr.Zero : il2cpp_field_get_value_object(fields.Presenter, IntPtr.Zero);
        return presenter == IntPtr.Zero ? ReadPhotographyScenePresenter(fields.PhotographyPresenter) : presenter;
    }

    private static (string Probe, string? Presenter, object? Screen, object? Live, int? InGameMode, WindowPath? Window, bool IsExamReplay)
        ReadScene(RuntimeFields runtimeFields, object? lastProduceScenario)
    {
        var fields = runtimeFields.Scene;
        var presenter = ReadScenePresenter(fields);
        if (presenter == IntPtr.Zero)
            return (fields.Presenter == IntPtr.Zero ? "field_missing" : "presenter_unavailable", null, null, null, null, null, false);

        var name = ReadObjectTypeName(presenter);
        if (name == ScreenIds.LiveScene)
        {
            var live = ReadLive(presenter, runtimeFields, lastProduceScenario);
            var readyScreen = live is null ? ReadLiveReadyScreen(runtimeFields, lastProduceScenario) : null;
            return ("ready", name, readyScreen, live, null, null, false);
        }

        var inGameMode = name == ScreenIds.ProduceScene
            ? ReadScalarField(presenter, "<SceneType>k__BackingField") as int?
            : null;
        WindowPath? window = name switch
        {
            ScreenIds.PhotographyScene => ReadPhotographyWindow(presenter),
            ScreenIds.OutGameScene => ReadWindowPath(presenter),
            _ when inGameMode is ProduceMode or ContestMode or SeminarMode or TowerMode or RefineMode => ReadWindowPath(presenter),
            _ => null,
        };
        if (window is not { } path)
            return ("ready", name, null, null, inGameMode, null, false);

        path = path with { Exam = path.Presenter == ScreenIds.ExamScreen ? ReadExamParameter(path.Current) : null };
        window = path;
        var examReplay = path.Presenter == ScreenIds.ExamScreen ? ReadExamReplay(path.Current, path.Exam, fields) : null;
        var photography = name == ScreenIds.PhotographyScene ? ReadPhotographyLayout(presenter) : null;
        var screen = ReadWindowScreen(path, fields, photography, examReplay, inGameMode);
        return ("ready", name, screen, null, inGameMode, window, examReplay is not null);
    }

    private static string? ReadObjectTypeName(IntPtr instance)
    {
        if (instance == IntPtr.Zero)
            return null;

        var type = il2cpp_object_get_class(instance);
        var name = Marshal.PtrToStringUTF8(il2cpp_class_get_name(type));
        var @namespace = Marshal.PtrToStringUTF8(il2cpp_class_get_namespace(type));
        return string.IsNullOrEmpty(@namespace) ? name : $"{@namespace}.{name}";
    }

    private static IntPtr InvokeObjectGetter(IntPtr instance, IntPtr method)
    {
        if (instance == IntPtr.Zero || method == IntPtr.Zero)
            return IntPtr.Zero;

        var value = il2cpp_runtime_invoke(method, instance, IntPtr.Zero, out var exception);
        return exception == IntPtr.Zero ? value : IntPtr.Zero;
    }

    private static IntPtr ReadObjectGetter(IntPtr instance, string getterName) => instance == IntPtr.Zero
        ? IntPtr.Zero
        : InvokeObjectGetter(instance, il2cpp_class_get_method_from_name(il2cpp_object_get_class(instance), getterName, 0));

    private static object? ReadScalarGetter(IntPtr instance, string getterName)
    {
        var getter = il2cpp_class_get_method_from_name(il2cpp_object_get_class(instance), getterName, 0);
        return getter == IntPtr.Zero ? null : DecodeScalar(InvokeObjectGetter(instance, getter), il2cpp_method_get_return_type(getter));
    }

    private static bool IsVisibleCanvasGroup(IntPtr group) =>
        ReadObjectTypeName(group) == "UnityEngine.CanvasGroup" &&
        ReadScalarGetter(group, "get_isActiveAndEnabled") is true &&
        ReadScalarGetter(group, "get_alpha") is float alpha && alpha is > 0f and <= 1f;

    private static string? ReadInterfaceString(IntPtr instance, IntPtr interfaceType, string getterName) =>
        ReadInterfaceScalar(instance, interfaceType, getterName) as string;

    private static object? ReadInterfaceScalar(IntPtr instance, IntPtr interfaceType, string getterName)
    {
        var declaration = il2cpp_class_get_method_from_name(interfaceType, getterName, 0);
        if (declaration == IntPtr.Zero)
            return null;

        var method = il2cpp_object_get_virtual_method(instance, declaration);
        return DecodeScalar(InvokeObjectGetter(instance, method), il2cpp_method_get_return_type(declaration));
    }

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_object_get_virtual_method(IntPtr instance, IntPtr method);
}
