namespace Doorstop;

public static partial class Entrypoint
{

    private static object? ReadIdolDearnessMap(IntPtr presenter)
    {
        var model = ReadObjectField(presenter, "_model");
        if (ReadObjectTypeName(model) != "Campus.OutGame.IdolDearnessLevelListScreenModel")
            return null;

        var character = ReadObjectGetter(model, "get_Character");
        if (ReadCharacterId(character) is not { } characterId)
            return null;

        var header = ReadObjectField(ReadObjectField(presenter, "_view"), "_headerView");
        var levelIcon = ReadObjectField(header, "_dearnessLevelIconView");
        var displayedCharacterName = ReadVisibleCampusText(ReadObjectField(header, "_characterNameText"), useTextGetter: true);
        var currentLevelText = ReadVisibleCampusText(ReadObjectField(levelIcon, "_dearnessLevelText"), useTextGetter: true);
        var maxLevelText = ReadVisibleCampusText(ReadObjectField(levelIcon, "_dearnessLevelMaxText"), useTextGetter: true);
        var currentLevel = ParseDearnessLevel(currentLevelText);
        var maxLevel = ParseDearnessLevel(maxLevelText);
        var maxLevelPrefix = maxLevelText?.TrimStart().FirstOrDefault();
        var levelText = currentLevelText;
        if (currentLevel is not null && maxLevel > 0)
            levelText += maxLevelPrefix is '/' or '／' ? maxLevelText : "/" + maxLevelText;

        var step = ReadObjectGetter(model, "get_CurrentStepNumber");
        var selectedStep = step != IntPtr.Zero ? ReadScalarGetter(step, "get_Value") as int? : null;
        return new
        {
            characterId,
            characterName = ReadScalarGetter(character, "get_Name") as string,
            displayedCharacterName,
            levelText,
            currentLevel,
            maxLevel = maxLevel > 0 ? maxLevel : null,
            selectedStep = selectedStep > 0 ? selectedStep : null,
        };
    }

    private static int? ParseDearnessLevel(string? text) =>
        int.TryParse(text?.Trim().TrimStart('/', '／'), out var level) && level >= 0 ? level : null;
}
