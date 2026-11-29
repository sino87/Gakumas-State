using System.Runtime.InteropServices;

namespace Doorstop;

public static partial class Entrypoint
{

    private enum PhotoContentType
    {
        Setting = 0,
        Photo = 1,
    }

    private static IntPtr ReadPhotographyScenePresenter(IntPtr field)
    {
        if (field == IntPtr.Zero)
            return IntPtr.Zero;

        var instance = il2cpp_field_get_value_object(field, IntPtr.Zero);
        if (ReadObjectTypeName(instance) != ScreenIds.PhotographyScene)
            return IntPtr.Zero;

        var model = ReadObjectField(instance, "_sceneModel");
        return ReadObjectTypeName(model) == "Campus.Photography.PhotographySceneModel" &&
            ReadScalarField(model, "<IsInitialized>k__BackingField") is true &&
            ReadScalarField(model, "<IsFinalized>k__BackingField") is false ? instance : IntPtr.Zero;
    }

    private static WindowPath? ReadPhotographyWindow(IntPtr presenter)
    {
        var model = ReadObjectField(presenter, "_sceneModel");
        var value = ReadObjectGetter(ReadObjectField(model, "_contentType"), "get_Value");
        if (ReadObjectTypeName(value) != "Campus.Photography.PhotoContentType")
            return null;

        var (field, name) = (PhotoContentType)Marshal.ReadInt32(il2cpp_object_unbox(value)) switch
        {
            PhotoContentType.Setting => ("_settingContent", ScreenIds.PhotographySettingContent),
            PhotoContentType.Photo => ("_photoContent", ScreenIds.PhotographyPhotoContent),
            _ => (null, null),
        };
        if (field is null || name is null)
            return null;

        var content = ReadObjectField(presenter, field);
        return ReadObjectTypeName(content) == name ? new WindowPath(content, IntPtr.Zero, name, new() { name }, null) : null;
    }

    private static object? ReadPhotographyLayout(IntPtr presenter)
    {
        var model = ReadObjectField(presenter, "_sceneModel");
        if (ReadObjectTypeName(model) != "Campus.Photography.PhotographySceneModel")
            return null;

        var layout = ReadObjectGetter(model, "get_LayoutSettingData");
        if (ReadObjectTypeName(layout) != "Campus.Photography.PhotographyLayoutSettingData")
            return null;

        var time = ReadObjectGetter(layout, "get_SelectedTimeType");
        int? timeOfDay = ReadObjectTypeName(time) == "Campus.Common.Proto.Client.Enums.PhotoBackgroundTimeType"
            ? Marshal.ReadInt32(il2cpp_object_unbox(time))
            : null;
        return new
        {
            location = ReadPhotographySelection(layout, "get_PhotoBackground", "PhotoBackground"),
            timeOfDay,
            selectedCamera = ReadScalarGetter(layout, "get_SelectedCamera") as int?,
            isVertical = ReadScalarGetter(model, "get_IsVerticalMode") as bool?,
            idolSlots = ReadPhotographyIdolSlots(layout),
        };
    }

    private static object[]? ReadPhotographyIdolSlots(IntPtr layout)
    {
        var slots = ReadReferenceCollection(ReadObjectGetter(layout, "get_IdolSlots"));
        if (slots is null)
            return null;

        var result = new object[slots.Length];
        for (var index = 0; index < slots.Length; index++)
        {
            var slot = slots[index];
            if (ReadObjectTypeName(slot) != "Campus.Photography.PhotographyIdolSlotData" ||
                ReadScalarGetter(slot, "get_IsEmpty") is not bool isEmpty)
                return null;

            var idol = isEmpty ? null : ReadPhotographySelection(slot, "get_Character", "Character");
            if (!isEmpty && idol is null)
                return null;

            result[index] = new
            {
                slotIndex = index,
                idol,
                bodyCostume = isEmpty ? null : ReadPhotographySelection(slot, "get_BodyCostume", "Costume"),
                headCostume = isEmpty ? null : ReadPhotographySelection(slot, "get_HeadCostume", "CostumeHead"),
            };
        }

        return result;
    }

    private static object? ReadPhotographySelection(IntPtr source, string getter, string type)
    {
        var value = ReadObjectGetter(source, getter);
        if (ReadObjectTypeName(value) != $"Campus.Common.Proto.Client.Master.{type}" ||
            ReadScalarGetter(value, "get_Id") is not string id || string.IsNullOrWhiteSpace(id))
            return null;

        var name = ReadScalarGetter(value, "get_Name") as string;
        return new { id, name = string.IsNullOrWhiteSpace(name) ? null : name };
    }
}
