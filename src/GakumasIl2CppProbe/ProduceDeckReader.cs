namespace Doorstop;

public static partial class Entrypoint
{
    private static List<object>? ReadProduceDeck(IntPtr selection, SceneFields fields, bool isMemory)
    {
        var deck = ReadObjectGetter(selection, isMemory ? "get_CurrentMemoryDeck" : "get_CurrentSupportCardDeck");
        if (ReadObjectTypeName(deck) != "Campus.Common.Data.ProduceDeck`1")
            return null;

        var resources = ReadReferenceCollection(ReadObjectField(deck, "<Resources>k__BackingField"));
        var resourceType = isMemory ? "Campus.Common.Data.ProduceMemory" : "Campus.Common.Data.ProduceSupportCard";
        var cardType = isMemory ? fields.UserMemoryType : fields.UserCardInfoType;
        var cardGetter = isMemory ? "get_IdolCardId" : "get_CardId";
        if (resources is null || cardType == IntPtr.Zero)
            return null;

        var cards = new List<object>(resources.Length);
        foreach (var resource in resources)
        {
            if (resource == IntPtr.Zero)
                continue;
            if (ReadObjectTypeName(resource) != resourceType ||
                !il2cpp_class_is_assignable_from(cardType, il2cpp_object_get_class(resource)) ||
                ReadScalarField(resource, "<Position>k__BackingField") is not int position || position < 0 ||
                ReadScalarField(resource, "<IsRental>k__BackingField") is not bool isRental)
                return null;

            var cardId = ReadInterfaceString(resource, cardType, cardGetter);
            if (string.IsNullOrWhiteSpace(cardId))
                continue;

            if (isMemory)
                cards.Add(new { position, isRental, idolCard = ReadIdolCardDetails(cardId, fields.Masters) });
            else
                cards.Add(new { position, isRental, supportCard = ReadSupportCardDetails(cardId, fields.Masters.SupportCard) });
        }

        return cards;
    }
}
