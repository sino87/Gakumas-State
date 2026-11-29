namespace Doorstop;

public static partial class Entrypoint
{
    private static object? ReadScreenOverlay(SceneFields fields)
    {
        var managerField = fields.ScreenLayerManager;
        if (managerField == IntPtr.Zero)
            return null;

        var manager = il2cpp_field_get_value_object(managerField, IntPtr.Zero);
        if (ReadObjectTypeName(manager) != "Campus.Common.ScreenLayerManager")
            return null;

        var layer = ReadObjectGetter(manager, "GetTopLayer");
        var id = ReadObjectTypeName(layer);
        if (id is null || ReadScalarField(layer, "<IsClosing>k__BackingField") is not false)
            return null;

        var commonView = ReadObjectField(ReadObjectField(layer, "_view"), "_commonView");
        var producerRankingEntry = id == ScreenIds.ProducerRankingCharacterDetailSheet ? ReadProducerRankingDetailSheet(layer) : null;
        var produceHistory = id == ScreenIds.ProduceHistoryOverlay ? ReadProduceHistory(layer, fields) : null;
        return new { id, title = ReadOverlayTitle(ReadObjectField(commonView, "_title")), producerRankingEntry, produceHistory };
    }
}
