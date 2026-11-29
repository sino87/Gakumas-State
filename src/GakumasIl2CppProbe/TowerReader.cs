namespace Doorstop;

public static partial class Entrypoint
{

    private static object? ReadTowerStage(IntPtr presenter, MasterGetters masters)
    {
        var model = ReadObjectField(presenter, "_model");
        if (ReadObjectTypeName(model) != "Campus.OutGame.TowerStageScreenModel" ||
            ReadScalarField(model, "<TowerId>k__BackingField") is not string towerId || string.IsNullOrWhiteSpace(towerId))
            return null;

        var character = ReadObjectField(model, "<Character>k__BackingField");
        if (ReadCharacterId(character) is not { } characterId)
            return null;

        var tower = ReadMasterEntry(masters.Tower, towerId, "Tower");
        var focusedFloor = ReadScalarField(model, "<FocusedLayerNumber>k__BackingField") as int?;
        var latestFloor = ReadScalarField(model, "<LatestStageNumber>k__BackingField") as int?;
        var floorCount = ReadScalarField(model, "<LayersCount>k__BackingField") as int?;
        var earnedStars = ReadScalarField(model, "<ReceivedTowerStar>k__BackingField") as int?;
        var maxStars = ReadScalarField(model, "<MaxTowerStar>k__BackingField") as int?;

        return new
        {
            towerId,
            title = string.Equals(ReadScalarField(tower, "characterId_") as string, characterId, StringComparison.Ordinal)
                ? ReadScalarField(tower, "title_") as string : null,
            characterId,
            characterName = ReadScalarGetter(character, "get_Name") as string,
            focusedFloor = focusedFloor > 0 ? focusedFloor : null,
            latestFloor = latestFloor > 0 ? latestFloor : null,
            floorCount = floorCount > 0 ? floorCount : null,
            earnedStars = maxStars > 0 && earnedStars >= 0 && earnedStars <= maxStars ? earnedStars : null,
            maxStars = maxStars > 0 ? maxStars : null,
        };
    }
}
