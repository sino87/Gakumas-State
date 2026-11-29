namespace Doorstop;

public static partial class Entrypoint
{
    private static object? ReadIdolCard(IntPtr presenter, MasterGetters masters)
    {
        var model = ReadObjectField(presenter, "_model");
        var list = ReadObjectField(model, "<CardListData>k__BackingField");
        var cardId = ReadScalarField(list, "<CurrentCardId>k__BackingField") as string;
        return string.IsNullOrWhiteSpace(cardId) ? null : ReadIdolCardDetails(cardId, masters);
    }

    private static object ReadIdolCardDetails(string cardId, MasterGetters masters)
    {
        var entry = ReadMasterEntry(masters.IdolCard, cardId, "IdolCard");
        var cardName = ReadScalarField(entry, "name_") as string;
        var characterId = ReadScalarField(entry, "characterId_") as string;
        var characterName = ReadCharacterName(masters.Character, characterId);

        return new { cardId, cardName, characterId, characterName };
    }
}
