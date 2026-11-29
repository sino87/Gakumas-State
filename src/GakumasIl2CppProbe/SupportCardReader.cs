namespace Doorstop;

public static partial class Entrypoint
{
    private static object? ReadSupportCard(IntPtr presenter, IntPtr masterGetter)
    {
        var model = ReadObjectField(presenter, "_model");
        if (ReadObjectTypeName(model) != "Campus.OutGame.CardSupportCardDetailScreenModel")
            return null;

        var getter = il2cpp_class_get_method_from_name(il2cpp_object_get_class(model), "get_CurrentUserCard", 0);
        var selected = InvokeObjectGetter(model, getter);
        if (ReadObjectTypeName(selected) != "Campus.Common.Proto.Client.Transaction.UserSupportCard" ||
            ReadScalarField(selected, "supportCardId_") is not string { Length: > 0 } cardId)
            return null;

        return ReadSupportCardDetails(cardId, masterGetter);
    }

    private static object ReadSupportCardDetails(string cardId, IntPtr masterGetter)
    {
        var entry = ReadMasterEntry(masterGetter, cardId, "SupportCard");
        var cardName = ReadScalarField(entry, "name_") as string;
        return new { cardId, cardName };
    }

    private static object? ReadStorySupportCard(IntPtr presenter, string storyId)
    {
        if (ReadObjectTypeName(presenter) != ScreenIds.StoryIdolSupportCardDetailScreen)
            return null;

        var model = ReadObjectField(presenter, "_model");
        var card = ReadObjectGetter(model, "get_SupportCard");
        if (ReadObjectTypeName(card) != "Campus.Common.Proto.Client.Master.SupportCard" ||
            ReadScalarField(card, "id_") is not string { Length: > 0 } cardId ||
            !ContainsRepeatedString(ReadObjectField(card, "produceStoryIds_"), storyId))
            return null;

        return new { cardId, cardName = ReadScalarField(card, "name_") as string };
    }
}
