using System.Runtime.InteropServices;

namespace Doorstop;

public static partial class Entrypoint
{
    private const int MaxReferenceCollectionSize = 64;

    private static bool ContainsRepeatedString(IntPtr collection, string value)
    {
        if (ReadObjectTypeName(collection) != "Google.Protobuf.Collections.RepeatedField`1" ||
            ReadScalarField(collection, "count") is not int count)
            return false;

        var items = ReadObjectField(collection, "array");
        var elementClass = GetReferenceArrayElementClass(items, count);
        if (elementClass == IntPtr.Zero ||
            Marshal.PtrToStringUTF8(il2cpp_class_get_namespace(elementClass)) != "System" ||
            Marshal.PtrToStringUTF8(il2cpp_class_get_name(elementClass)) != "String")
            return false;

        for (var index = 0; index < count; index++)
        {
            var item = ReadReferenceArrayItem(items, index);
            if (item != IntPtr.Zero && il2cpp_string_length(item) == value.Length &&
                string.Equals(Marshal.PtrToStringUni(il2cpp_string_chars(item), value.Length), value, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static IntPtr ReadReferenceCollectionItem(IntPtr collection, int index)
    {
        if (index < 0)
            return IntPtr.Zero;

        if (ReadObjectTypeName(collection) == "System.Collections.Generic.List`1")
        {
            if (ReadScalarField(collection, "_version") is not int version ||
                ReadScalarField(collection, "_size") is not int count || index >= count)
                return IntPtr.Zero;

            var item = ReadReferenceArrayItemAt(ReadObjectField(collection, "_items"), index);
            return version == ReadScalarField(collection, "_version") as int? ? item : IntPtr.Zero;
        }

        return ReadReferenceArrayItemAt(collection, index);
    }

    private static IntPtr ReadReferenceArrayItemAt(IntPtr array, int index) =>
        GetReferenceArrayElementClass(array, index + 1) != IntPtr.Zero
            ? ReadReferenceArrayItem(array, index) : IntPtr.Zero;

    private static IntPtr[]? ReadReferenceCollection(IntPtr collection, int maxSize = MaxReferenceCollectionSize)
    {
        if (ReadObjectTypeName(collection) == "System.Collections.ObjectModel.ReadOnlyCollection`1")
            collection = ReadObjectField(collection, "list");
        if (collection == IntPtr.Zero)
            return null;

        if (ReadObjectTypeName(collection) == "System.Collections.Generic.List`1")
        {
            if (ReadScalarField(collection, "_version") is not int version || ReadScalarField(collection, "_size") is not int count)
                return null;

            var result = ReadReferenceArray(ReadObjectField(collection, "_items"), count, maxSize);
            return version == ReadScalarField(collection, "_version") as int? ? result : null;
        }

        if (il2cpp_class_get_rank(il2cpp_object_get_class(collection)) != 1)
            return null;

        var length = il2cpp_array_length(collection);
        return length <= (nuint)maxSize ? ReadReferenceArray(collection, (int)length, maxSize) : null;
    }

    private static IntPtr[]? ReadReferenceArray(IntPtr items, int count, int maxSize)
    {
        if (count == 0)
            return Array.Empty<IntPtr>();
        if (count < 0 || count > maxSize || GetReferenceArrayElementClass(items, count) == IntPtr.Zero)
            return null;

        var result = new IntPtr[count];
        for (var index = 0; index < count; index++)
            result[index] = ReadReferenceArrayItem(items, index);

        return result;
    }
}
