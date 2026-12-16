using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using GakumasGameState.Diagnostics;

namespace Doorstop;

public static partial class Entrypoint
{
    private sealed class ObjectInspector(nint domain, SceneFields fields, Func<bool> cancelled) : IDisposable
    {
        private readonly InspectionLimits limits = new();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly List<UiGcRoot> handles = [];
        private readonly Dictionary<nint, (int Id, int Depth)> references = [];
        private readonly List<UiDumpIssue> issues = [];
        private readonly List<InspectionMember> members = [];
        private int nodeCount;
        private int textCount;

        private readonly record struct Target(nint Value, nint Type, string Name, string? DeclaredType,
            bool Static = false, string? Failure = null);
        private sealed class TextLimitException : Exception { }

        internal InspectionResult Capture(DiagnosticRequest request, uint thread, uint windowThread)
        {
            var at = DateTimeOffset.UtcNow;
            var query = request.Query!;
            query.Validate();
            UiDumpContext? before = null;
            UiDumpContext? after = null;
            InspectionValue? result = null;
            try
            {
                before = Context();
                if (query.Root == "roots")
                {
                    var roots = ResolveRoots();
                    var children = new List<InspectionValue>();
                    foreach (var root in roots)
                    {
                        if (!Continue())
                            break;
                        children.Add(Expand(root, query, 0));
                    }
                    result = new("roots", null, null, "object") { Children = children };
                }
                else
                {
                    var target = Resolve(query);
                    foreach (var step in query.Path)
                    {
                        if (target.Failure is not null || (!target.Static && target.Value == 0) || !Continue())
                            break;
                        target = step.Field is { } field ? Field(target, field) :
                            step.Getter is { } getter ? Getter(target, getter) : Element(target, step.Index!.Value);
                    }
                    result = Expand(target, query, query.Depth);
                    if (query.IncludeMetadata && target.Type != 0 && target.Failure is null && Continue())
                        Metadata(target.Type);
                }
                after = Context();
            }
            catch (TextLimitException) { }
            catch (Exception failure) when (failure is not AccessViolationException)
            {
                Issue("capture", failure.Message);
            }
            finally { Dispose(); }
            var changed = before is not null && after is not null && !UiDumpContextEquals(before, after);
            if (changed)
                Issue("capture", "context_changed");
            var status = cancelled() ? "cancelled" : result is null ? "failed" : issues.Count > 0 ? "partial" : "complete";
            return new(request.RequestId, request.SessionId, status, at, DateTimeOffset.UtcNow, clock.Elapsed.TotalMilliseconds,
                thread, windowThread, before, after, changed, result, members, issues, limits);
        }

        private UiDumpContext? Context()
        {
            try { return ReadUiDumpContext(fields); }
            catch (Exception failure) when (failure is not AccessViolationException)
            {
                Issue("context", failure.Message);
                return null;
            }
        }

        private List<Target> ResolveRoots()
        {
            var scene = Keep(ReadScenePresenter(fields));
            var roots = new List<Target> { Object(scene, "scene") };
            if (scene != 0)
            {
                var parents = new List<nint>();
                var navigation = new List<NavigationNode>();
                var current = scene;
                nint previous = 0;
                var seen = new HashSet<nint>();
                while (parents.Count < MaxWindowDepth && current != 0 && seen.Add(current) && Continue())
                {
                    var children = ReadObjectField(current, "_children");
                    if (children == 0)
                        break;
                    var (child, sibling, _) = ReadTopWindowNodes(children, ReadObjectTypeName(current) == ScreenIds.HomeWindow, navigation, parents.Count);
                    if (child == 0 || child == current)
                        break;
                    parents.Add(current);
                    current = Keep(child);
                    previous = Keep(sibling);
                    if (navigation.Count < MaxNavigationStackSize)
                        navigation.Add(new(current, ReadObjectTypeName(current) ?? ""));
                }
                roots.Add(Object(current, "current"));
                roots.Add(Object(previous, "previous"));
                for (var index = 0; index < parents.Count; index++)
                    roots.Add(Object(parents[parents.Count - index - 1], "parent[" + index + "]"));
                for (var index = 0; index < navigation.Count; index++)
                    roots.Add(Object(navigation[index].Instance, "navigation[" + index + "]"));
            }
            var manager = fields.ScreenLayerManager == 0 ? 0 : Keep(il2cpp_field_get_value_object(fields.ScreenLayerManager, 0));
            roots.Add(Object(manager == 0 ? 0 : ReadObjectGetter(manager, "GetTopLayer"), "overlay"));
            return roots;
        }

        private Target Resolve(InspectionQuery query)
        {
            if (query.Root == "type")
            {
                var name = query.Type!;
                var image = FindImage(domain, name.Assembly);
                var type = image == 0 ? 0 : il2cpp_class_from_name(image, name.Namespace, name.Name);
                return new(0, type, name.Name, TypeName(type), true, type == 0 ? "type_missing" : null);
            }
            var key = query.Root is "parent" or "navigation" ? query.Root + "[" + query.RootIndex + "]" : query.Root;
            return ResolveRoots().FirstOrDefault(root => root.Name == key) is var target && target.Name is not null
                ? target : new(0, 0, key, null, Failure: "root_missing");
        }

        private Target Object(nint value, string name, nint declared = 0)
        {
            Keep(value);
            return new(value, value == 0 ? (declared == 0 ? 0 : il2cpp_class_from_type(declared)) : il2cpp_object_get_class(value),
                name, declared == 0 ? null : TypeFromDeclaration(declared));
        }

        private Target Field(Target target, string name)
        {
            var field = il2cpp_class_get_field_from_name(target.Type, name);
            if (field == 0)
                return target with { Name = name, Failure = "field_missing" };
            if (IsStatic(field) != target.Static)
                return target with { Name = name, Failure = "field_scope_mismatch" };
            var declaration = il2cpp_field_get_type(field);
            if (!Readable(declaration))
                return new(0, 0, name, TypeFromDeclaration(declaration), Failure: "unsupported_type");
            return Object(il2cpp_field_get_value_object(field, target.Value), name, declaration);
        }

        private Target Getter(Target target, string name)
        {
            var property = il2cpp_class_get_property_from_name(target.Type, name);
            var method = property == 0 ? 0 : il2cpp_property_get_get_method(property);
            if (method == 0)
                return target with { Name = name, Failure = "getter_missing" };
            var declaration = il2cpp_method_get_return_type(method);
            var isStatic = (il2cpp_method_get_flags(method, out _) & (uint)MethodAttributes.Static) != 0;
            if (isStatic != target.Static || il2cpp_method_get_param_count(method) != 0 || !Readable(declaration) ||
                il2cpp_method_is_generic(method) || (!target.Static && il2cpp_class_is_valuetype(target.Type)))
                return new(0, 0, name, TypeFromDeclaration(declaration), Failure: "unsupported_getter");
            var value = il2cpp_runtime_invoke(method, target.Value, 0, out var error);
            if (error != 0)
                return new(0, 0, name, TypeFromDeclaration(declaration), Failure: "getter_exception:" + ReadObjectTypeName(error));
            return Object(value, name, declaration);
        }

        private bool Collection(Target target, out nint array, out int count)
        {
            array = 0;
            count = 0;
            if (il2cpp_class_get_rank(target.Type) == 1)
            {
                array = target.Value;
                var length = il2cpp_array_length(array);
                if (length > int.MaxValue)
                    throw new InvalidOperationException("collection_size_invalid");
                count = (int)length;
                return true;
            }
            var name = ReadObjectTypeName(target.Value);
            var repeated = name == "Google.Protobuf.Collections.RepeatedField`1";
            if (!repeated && name != "System.Collections.Generic.List`1")
                return false;
            var size = Field(target, repeated ? "count" : "_size");
            var storage = Field(target, repeated ? "array" : "_items");
            if (size.Failure is not null || storage.Failure is not null || size.Value == 0 || storage.Value == 0 ||
                il2cpp_class_get_rank(storage.Type) != 1 || Scalar(size, out _) is not int lengthValue || lengthValue < 0 ||
                (nuint)lengthValue > il2cpp_array_length(storage.Value))
                throw new InvalidOperationException("collection_storage_invalid");
            array = storage.Value;
            count = lengthValue;
            return true;
        }

        private Target Element(Target target, int index)
        {
            if (!Collection(target, out var array, out var count))
                return target with { Name = "[" + index + "]", Failure = "unsupported_collection" };
            if (index < 0 || index >= count)
                return target with { Name = "[" + index + "]", Failure = "index_out_of_range" };
            var arrayType = il2cpp_object_get_class(array);
            var elementType = il2cpp_class_get_element_class(arrayType);
            var size = il2cpp_array_element_size(arrayType);
            if (elementType == 0 || size <= 0)
                throw new InvalidOperationException("collection_element_invalid");
            var declaration = il2cpp_class_get_type(elementType);
            if (!Readable(declaration))
                return new(0, 0, "[" + index + "]", TypeFromDeclaration(declaration), Failure: "unsupported_type");
            var address = array + checked((nint)il2cpp_array_object_header_size() + (nint)((long)index * size));
            var value = il2cpp_class_is_valuetype(elementType)
                ? il2cpp_value_box(elementType, address) : size == nint.Size ? Marshal.ReadIntPtr(address) : 0;
            return Object(value, "[" + index + "]", declaration);
        }

        private InspectionValue Expand(Target target, InspectionQuery query, int depth)
        {
            nodeCount++;
            var result = new InspectionValue(target.Name, target.DeclaredType, null, "object");
            try
            {
                result = result with { RuntimeType = TypeName(target.Type) };
                if (target.Failure is { } failure)
                {
                    Issue(target.Name, failure);
                    return result with { Status = failure };
                }
                if (!target.Static && target.Value == 0)
                    return result with { Status = "null" };
                if (!Continue())
                    return result with { Status = cancelled() ? "cancelled" : "limit" };
                if (!target.Static)
                {
                    var scalar = Scalar(target, out var supported);
                    if (supported)
                        return result with { Status = "value", Value = scalar };
                    if (!il2cpp_class_is_valuetype(target.Type))
                    {
                        var seen = references.TryGetValue(target.Value, out var reference);
                        if (seen && reference.Depth >= depth)
                            return result with { Status = "reference", ReferenceId = reference.Id };
                        var id = seen ? reference.Id : references.Count + 1;
                        references[target.Value] = (id, depth);
                        result = result with { ReferenceId = id };
                    }
                }
                var children = new List<InspectionValue>();
                result = result with { Children = depth > 0 ? children : null };
                if (!target.Static && Collection(target, out _, out var count))
                {
                    result = result with { Status = "collection", Count = count };
                    if (depth > 0)
                        for (var index = query.Offset; index < count && (long)index < (long)query.Offset + query.Count && Continue(); index++)
                            children.Add(Expand(Element(target, index), query, depth - 1));
                }
                else if (depth > 0)
                {
                    var visitedTypes = new HashSet<nint>();
                    for (var type = target.Type; type != 0 && visitedTypes.Count < 32 && visitedTypes.Add(type) && Continue(); type = il2cpp_class_get_parent(type))
                    {
                        nint iterator = 0;
                        for (var field = il2cpp_class_get_fields(type, ref iterator); field != 0 && Continue(); field = il2cpp_class_get_fields(type, ref iterator))
                        {
                            if (IsStatic(field) != target.Static)
                                continue;
                            var name = NativeName(il2cpp_field_get_name(field));
                            var declaration = il2cpp_field_get_type(field);
                            var child = Readable(declaration)
                                ? Object(il2cpp_field_get_value_object(field, target.Value), name, declaration)
                                : new Target(0, 0, name, TypeFromDeclaration(declaration), Failure: "unsupported_type");
                            children.Add(Expand(child, query, depth - 1));
                        }
                    }
                }
                return result;
            }
            catch (TextLimitException)
            {
                return result with { Status = "limit" };
            }
        }

        private object? Scalar(Target target, out bool supported)
        {
            var declaration = il2cpp_class_get_type(target.Type);
            var kind = il2cpp_type_get_type(declaration);
            if (kind == 0x0e)
            {
                supported = true;
                var length = il2cpp_string_length(target.Value);
                if (length < 0)
                    throw new InvalidOperationException("string_length_invalid");
                var keep = Math.Min(length, Math.Min(limits.MaxTextCharacters, Math.Max(0, limits.MaxTotalTextCharacters - textCount)));
                if (keep < length)
                    Issue(target.Name, "text_limit");
                textCount += keep;
                return Marshal.PtrToStringUni(il2cpp_string_chars(target.Value), keep);
            }
            var underlying = il2cpp_class_is_enum(target.Type) ? il2cpp_class_enum_basetype(target.Type) : 0;
            if (underlying != 0)
                kind = il2cpp_type_get_type(underlying);
            supported = kind is >= 0x02 and <= 0x0d;
            if (!supported)
                return null;
            var data = il2cpp_object_unbox(target.Value);
            object value = kind switch
            {
                0x02 => Marshal.ReadByte(data) != 0,
                0x03 => ((char)(ushort)Marshal.ReadInt16(data)).ToString(),
                0x04 => (sbyte)Marshal.ReadByte(data),
                0x05 => Marshal.ReadByte(data),
                0x06 => Marshal.ReadInt16(data),
                0x07 => (ushort)Marshal.ReadInt16(data),
                0x08 => Marshal.ReadInt32(data),
                0x09 => (uint)Marshal.ReadInt32(data),
                0x0a => Marshal.ReadInt64(data),
                0x0b => (ulong)Marshal.ReadInt64(data),
                0x0c => BitConverter.Int32BitsToSingle(Marshal.ReadInt32(data)),
                _ => BitConverter.Int64BitsToDouble(Marshal.ReadInt64(data)),
            };
            if ((value is float single && !float.IsFinite(single)) || (value is double real && !double.IsFinite(real)))
            {
                Issue(target.Name, "non_finite_number");
                return value.ToString();
            }
            return value;
        }

        private void Metadata(nint initial)
        {
            var seen = new HashSet<nint>();
            for (var type = initial; type != 0 && seen.Count < 32 && seen.Add(type) && Continue(); type = il2cpp_class_get_parent(type))
            {
                var declaring = TypeName(type);
                nint iterator = 0;
                for (var field = il2cpp_class_get_fields(type, ref iterator); field != 0 && MemberBudget(); field = il2cpp_class_get_fields(type, ref iterator))
                    members.Add(new("field", NativeName(il2cpp_field_get_name(field)), declaring, TypeFromDeclaration(il2cpp_field_get_type(field)), IsStatic(field)));
                iterator = 0;
                for (var property = il2cpp_class_get_properties(type, ref iterator); property != 0 && MemberBudget(); property = il2cpp_class_get_properties(type, ref iterator))
                {
                    var getter = il2cpp_property_get_get_method(property);
                    var setter = il2cpp_property_get_set_method(property);
                    var method = getter == 0 ? setter : getter;
                    members.Add(new("property", NativeName(il2cpp_property_get_name(property)), declaring,
                        getter == 0 ? null : TypeFromDeclaration(il2cpp_method_get_return_type(getter)),
                        method != 0 && (il2cpp_method_get_flags(method, out _) & (uint)MethodAttributes.Static) != 0));
                }
                iterator = 0;
                for (var method = il2cpp_class_get_methods(type, ref iterator); method != 0 && MemberBudget(); method = il2cpp_class_get_methods(type, ref iterator))
                {
                    var count = il2cpp_method_get_param_count(method);
                    var parameters = new List<string>();
                    for (uint index = 0; index < Math.Min(count, 64) && Continue(); index++)
                        parameters.Add(TypeFromDeclaration(il2cpp_method_get_param(method, index)) ?? "?");
                    members.Add(new("method", NativeName(il2cpp_method_get_name(method)), declaring,
                        TypeFromDeclaration(il2cpp_method_get_return_type(method)),
                        (il2cpp_method_get_flags(method, out _) & (uint)MethodAttributes.Static) != 0, parameters));
                }
            }
        }

        private bool MemberBudget()
        {
            if (members.Count >= limits.MaxMembers)
            {
                Issue("metadata", "member_limit");
                return false;
            }
            return Continue();
        }

        private bool Continue()
        {
            if (cancelled())
                return false;
            if (textCount >= limits.MaxTotalTextCharacters)
            {
                Issue("capture", "total_text_limit");
                return false;
            }
            if (nodeCount >= limits.MaxNodes || clock.ElapsedMilliseconds >= limits.MaxCaptureMilliseconds)
            {
                Issue("capture", nodeCount >= limits.MaxNodes ? "node_limit" : "time_limit");
                return false;
            }
            return true;
        }

        private void Issue(string scope, string code)
        {
            var issue = new UiDumpIssue(scope, code);
            if (issues.Count < 128 && !issues.Contains(issue))
                issues.Add(issue);
        }

        private static bool Readable(nint declaration) => declaration != 0 && !il2cpp_type_is_byref(declaration) &&
            il2cpp_type_get_type(declaration) is >= 0x02 and <= 0x0e or 0x11 or 0x12 or 0x14 or 0x15 or 0x1c or 0x1d;

        private nint Keep(nint value)
        {
            if (value != 0)
                handles.Add(new UiGcRoot(value));
            return value;
        }

        private string? TypeName(nint type) => type == 0 ? null : TypeFromDeclaration(il2cpp_class_get_type(type));
        private string? TypeFromDeclaration(nint declaration)
        {
            if (declaration == 0)
                return null;
            var text = il2cpp_type_get_name(declaration);
            try { return NativeName(text); }
            finally { if (text != 0) il2cpp_free(text); }
        }

        private string NativeName(nint text)
        {
            if (text == 0)
                return "";
            var length = 0;
            while (length < 4096 && Marshal.ReadByte(text, length) != 0)
                length++;
            var value = Marshal.PtrToStringUTF8(text, length) ?? "";
            if (value.Length > limits.MaxTotalTextCharacters - textCount)
            {
                textCount = limits.MaxTotalTextCharacters;
                Issue("capture", "total_text_limit");
                throw new TextLimitException();
            }
            textCount += value.Length;
            return value;
        }

        public void Dispose()
        {
            for (var index = handles.Count - 1; index >= 0; index--)
                handles[index].Dispose();
            handles.Clear();
        }
    }

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint il2cpp_class_get_fields(nint type, ref nint iterator);
    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint il2cpp_field_get_name(nint field);
    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint il2cpp_class_get_properties(nint type, ref nint iterator);
    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint il2cpp_class_get_property_from_name(nint type, string name);
    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint il2cpp_property_get_get_method(nint property);
    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint il2cpp_property_get_set_method(nint property);
    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint il2cpp_property_get_name(nint property);
    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool il2cpp_method_is_generic(nint method);
    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint il2cpp_type_get_name(nint type);
    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern void il2cpp_free(nint memory);
    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint il2cpp_value_box(nint type, nint data);
    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool il2cpp_class_is_enum(nint type);
    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool il2cpp_type_is_byref(nint type);
}
