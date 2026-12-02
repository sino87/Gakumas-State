using System.Runtime.InteropServices;
using GakumasGameState.Diagnostics;

namespace Doorstop;

public static partial class Entrypoint
{
    private sealed class UnityUiTree : IUiDumpTree
    {
        private readonly nint canvas;
        private readonly nint component;
        private readonly nint behaviour;
        private readonly nint tmpText;
        private readonly nint uiText;
        private readonly nint selectable;
        private readonly nint canvasGroup;
        private readonly nint findObjects;
        private readonly nint getComponents;
        private readonly UiDumpTraversal capture;

        internal UnityUiTree(nint domain, UiDumpTraversal capture)
        {
            this.capture = capture;
            var core = RequireImage("UnityEngine.CoreModule.dll");
            var ui = RequireImage("UnityEngine.UI.dll");
            var uiModule = RequireImage("UnityEngine.UIModule.dll");
            canvas = RequireType(uiModule, "UnityEngine", "Canvas");
            component = RequireType(core, "UnityEngine", "Component");
            behaviour = RequireType(core, "UnityEngine", "Behaviour");
            tmpText = RequireType(RequireImage("Unity.TextMeshPro.dll"), "TMPro", "TMP_Text");
            uiText = RequireType(ui, "UnityEngine.UI", "Text");
            selectable = RequireType(ui, "UnityEngine.UI", "Selectable");
            canvasGroup = RequireType(uiModule, "UnityEngine", "CanvasGroup");
            findObjects = FindUiMethod(RequireType(core, "UnityEngine", "Object"), "FindObjectsByType",
                ["System.Type", "UnityEngine.FindObjectsInactive", "UnityEngine.FindObjectsSortMode"]);
            getComponents = FindUiMethod(RequireType(core, "UnityEngine", "GameObject"), "GetComponents", ["System.Type"]);
            if (findObjects == 0 || getComponents == 0)
                throw new InvalidOperationException("ui_dump_unity_methods_missing");

            nint RequireImage(string name) => FindImage(domain, name) is var image && image != 0
                ? image : throw new InvalidOperationException("ui_dump_image_missing:" + name);
            static nint RequireType(nint image, string space, string name) => il2cpp_class_from_name(image, space, name) is var type && type != 0
                ? type : throw new InvalidOperationException("ui_dump_type_missing:" + space + "." + name);
        }

        public unsafe IReadOnlyList<nint> GetRoots(bool includeInactive)
        {
            var inactive = includeInactive ? 1 : 0;
            var sort = 0;
            nint* arguments = stackalloc nint[] { il2cpp_type_get_object(il2cpp_class_get_type(canvas)), (nint)(&inactive), (nint)(&sort) };
            var array = InvokeUi(findObjects, 0, (nint)arguments);
            using var root = new UiGcRoot(array);
            var canvases = ReadUiArray(array, UiDumpTraversal.MaxNodes, "canvases");
            var roots = new List<nint>();
            foreach (var value in canvases)
            {
                if (!capture.CanContinue())
                    break;
                var rootCanvas = ReadObjectGetter(value, "get_rootCanvas");
                if (rootCanvas == 0)
                    capture.AddIssue("canvas", "root_canvas_unavailable");
                if (rootCanvas != value)
                    continue;
                var transform = ReadObjectGetter(value, "get_transform");
                if (transform != 0)
                    roots.Add(transform);
                else
                    capture.AddIssue("canvas", "transform_unavailable");
            }
            return roots;
        }

        public unsafe UiDumpNode ReadNode(nint transform, int id, int? parentId, int siblingIndex, string parentPath)
        {
            var scope = "node:" + id;
            var gameObject = ReadObjectGetter(transform, "get_gameObject");
            if (gameObject == 0)
                throw new InvalidOperationException("ui_dump_object_unavailable");
            var name = ReadUiString(ReadObjectGetter(gameObject, "get_name"), scope, 256);
            var segment = $"{siblingIndex}:{name?.Replace("/", "\\/", StringComparison.Ordinal)}";
            var path = parentPath.Length == 0 ? segment : parentPath + "/" + segment;
            nint* arguments = stackalloc nint[] { il2cpp_type_get_object(il2cpp_class_get_type(component)) };
            var array = InvokeUi(getComponents, gameObject, (nint)arguments);
            using var root = new UiGcRoot(array);
            var components = new List<UiDumpComponent>();
            foreach (var value in ReadUiArray(array, UiDumpTraversal.MaxComponents, scope))
            {
                if (!capture.CanContinue())
                    break;
                if (value == 0)
                {
                    capture.AddIssue(scope, "component_unavailable");
                    continue;
                }
                var type = il2cpp_object_get_class(value);
                var typeName = ReadObjectTypeName(value);
                var enabled = Is(behaviour) ? ReadScalarGetter(value, "get_enabled") as bool? : null;
                var text = Is(tmpText) || Is(uiText)
                    ? ReadUiString(ReadObjectGetter(value, "get_text"), scope, UiDumpTraversal.MaxTextCharacters) : null;
                var interactable = Is(selectable) ? ReadScalarGetter(value, "get_interactable") as bool? : null;
                var alpha = Is(canvasGroup) ? ReadScalarGetter(value, "get_alpha") as float? : null;
                if (alpha is { } opacity && !float.IsFinite(opacity))
                {
                    capture.AddIssue(scope, "alpha_invalid");
                    alpha = null;
                }
                components.Add(new(typeName, enabled, text, interactable, alpha));
                bool Is(nint expected) => il2cpp_class_is_assignable_from(expected, type);
            }
            return new(id, parentId, siblingIndex, name, path,
                ReadScalarGetter(gameObject, "get_activeSelf") as bool?,
                ReadScalarGetter(gameObject, "get_activeInHierarchy") as bool?, components);
        }

        public int GetChildCount(nint transform)
        {
            if (ReadScalarGetter(transform, "get_childCount") is int count && count >= 0)
                return count;
            throw new InvalidOperationException("ui_dump_child_count_unavailable");
        }

        public unsafe nint GetChild(nint transform, int index)
        {
            var method = il2cpp_class_get_method_from_name(il2cpp_object_get_class(transform), "GetChild", 1);
            if (method == 0)
                throw new InvalidOperationException("ui_dump_child_method_missing");
            nint* arguments = stackalloc nint[] { (nint)(&index) };
            var child = InvokeUi(method, transform, (nint)arguments);
            return child != 0 ? child : throw new InvalidOperationException("ui_dump_child_unavailable");
        }

        private nint[] ReadUiArray(nint array, int limit, string scope)
        {
            if (array == 0 || il2cpp_class_get_rank(il2cpp_object_get_class(array)) != 1)
                throw new InvalidOperationException("ui_dump_array_unavailable");
            var length = il2cpp_array_length(array);
            var count = (int)Math.Min(length, (nuint)limit);
            if (length > (nuint)limit)
                capture.AddIssue(scope, "array_limit");
            return ReadReferenceArray(array, count, limit) ?? throw new InvalidOperationException("ui_dump_array_type_invalid");
        }

        private string? ReadUiString(nint value, string scope, int limit)
        {
            if (value == 0)
                return null;
            var length = il2cpp_string_length(value);
            if (length < 0 || length > limit)
            {
                capture.AddIssue(scope, "text_limit");
                return null;
            }
            return capture.KeepText(Marshal.PtrToStringUni(il2cpp_string_chars(value), length), scope);
        }
    }

    private static nint FindUiMethod(nint type, string name, string[] parameters)
    {
        var iterator = nint.Zero;
        for (var method = il2cpp_class_get_methods(type, ref iterator); method != 0;
            method = il2cpp_class_get_methods(type, ref iterator))
        {
            if (Marshal.PtrToStringUTF8(il2cpp_method_get_name(method)) != name ||
                il2cpp_method_get_param_count(method) != parameters.Length)
                continue;
            var matches = true;
            for (var index = 0; index < parameters.Length; index++)
            {
                var parameter = il2cpp_class_from_type(il2cpp_method_get_param(method, (uint)index));
                var space = Marshal.PtrToStringUTF8(il2cpp_class_get_namespace(parameter));
                var typeName = Marshal.PtrToStringUTF8(il2cpp_class_get_name(parameter));
                if ((string.IsNullOrEmpty(space) ? typeName : space + "." + typeName) != parameters[index])
                    matches = false;
            }
            if (matches)
                return method;
        }
        return 0;
    }

    private static nint InvokeUi(nint method, nint instance, nint arguments)
    {
        var value = il2cpp_runtime_invoke(method, instance, arguments, out var error);
        if (error != 0)
            throw new InvalidOperationException("ui_dump_unity_exception:" + ReadObjectTypeName(error));
        return value;
    }

    private static UiDumpContext ReadUiDumpContext(SceneFields fields)
    {
        var scene = ReadScenePresenter(fields);
        WindowPath? path = scene == 0 ? null : ReadWindowPath(scene);
        var titleView = ReadObjectField(ReadObjectField(path?.Current ?? 0, "_view"), "_overlayTitleView");
        var manager = fields.ScreenLayerManager == 0 ? 0 : il2cpp_field_get_value_object(fields.ScreenLayerManager, 0);
        var layer = ReadObjectGetter(manager, "GetTopLayer");
        var overlayView = ReadObjectField(ReadObjectField(layer, "_view"), "_commonView");
        return new(ReadObjectTypeName(scene), path?.Presenter, ReadOverlayTitle(titleView),
            path?.Path ?? [], path?.NavigationStack?.Select(node => node.Presenter).ToArray(),
            ReadObjectTypeName(layer), ReadOverlayTitle(ReadObjectField(overlayView, "_title")), ReadLoadingState(fields)?.IsActive);
    }

    private static bool UiDumpContextEquals(UiDumpContext before, UiDumpContext after) =>
        before.ScenePresenter == after.ScenePresenter && before.ScreenPresenter == after.ScreenPresenter &&
        before.Title == after.Title && before.OverlayPresenter == after.OverlayPresenter &&
        before.OverlayTitle == after.OverlayTitle && before.IsLoading == after.IsLoading &&
        before.Path.SequenceEqual(after.Path) &&
        (before.NavigationStack ?? []).SequenceEqual(after.NavigationStack ?? []);

    private sealed class UiGcRoot : IDisposable
    {
        private readonly nint handle;
        internal UiGcRoot(nint value)
        {
            if (value != 0)
                handle = il2cpp_gchandle_new(value, false);
            if (value != 0 && handle == 0)
                throw new InvalidOperationException("ui_dump_gc_handle_unavailable");
        }
        public void Dispose()
        {
            if (handle != 0)
                il2cpp_gchandle_free(handle);
        }
    }

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint il2cpp_class_get_type(nint type);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint il2cpp_type_get_object(nint type);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint il2cpp_gchandle_new(nint value, [MarshalAs(UnmanagedType.I1)] bool pinned);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern void il2cpp_gchandle_free(nint handle);
}
