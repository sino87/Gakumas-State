namespace Doorstop;

public static partial class Entrypoint
{
    private const int GashaPageType = 2;

    private static bool IsGashaPreviewStack(IntPtr items)
    {
        var home = ReadReferenceArrayItem(items, 0);
        if (ReadObjectTypeName(home) != ScreenIds.HomeTopScreen ||
            ReadObjectTypeName(ReadReferenceArrayItem(items, 1)) is not
                (ScreenIds.CardIdolCardPreviewScreen or ScreenIds.CardSupportCardDetailScreen))
            return false;

        var pageGroup = ReadObjectField(home, "_pageGroup");
        return ReadScalarField(pageGroup, "<CurrentPageType>k__BackingField") is GashaPageType;
    }

    private static object? ReadSelectedGasha(IntPtr pageGroup, IntPtr infoType)
    {
        if (pageGroup == IntPtr.Zero || infoType == IntPtr.Zero)
            return null;

        var currentPage = il2cpp_class_get_method_from_name(il2cpp_object_get_class(pageGroup), "GetCurrentPage", 0);
        var page = InvokeObjectGetter(pageGroup, currentPage);
        if (ReadObjectTypeName(page) != "Campus.OutGame.HomeGashaPagePresenter")
            return null;

        var list = ReadObjectField(page, "_gashaList");
        var item = ReadObjectField(list, "<SelectedItemModel>k__BackingField");
        var info = ReadObjectField(item, "<GashaInfo>k__BackingField");
        if (info == IntPtr.Zero || !il2cpp_class_is_assignable_from(infoType, il2cpp_object_get_class(info)))
            return null;

        var id = ReadInterfaceString(info, infoType, "get_Id");
        var name = ReadInterfaceString(info, infoType, "get_Name");
        return string.IsNullOrWhiteSpace(name) ? null : new { id, name };
    }
}
