namespace Doorstop;

public static partial class Entrypoint
{

    private static object? ReadIdolStorySelection(IntPtr presenter, IntPtr characterMasterGetter)
    {
        if (ReadObjectTypeName(presenter) != ScreenIds.StoryIdolScreen)
            return null;

        var model = ReadObjectField(presenter, "_model");
        if (ReadObjectTypeName(model) != "Campus.OutGame.StoryIdolScreenModel")
            return null;

        var character = ReadObjectField(model, "<Character>k__BackingField");
        if (ReadCharacterId(character) is not { } characterId)
            return null;

        var tab = ReadObjectField(presenter, "_tab");
        var tabPresenter = ReadObjectTypeName(ReadObjectGetter(tab, "GetCurrentPage"));
        return new { characterId, characterName = ReadCharacterName(characterMasterGetter, characterId), tabPresenter };
    }
}
