namespace Doorstop;

public static partial class Entrypoint
{
    private static string? ReadHighScoreEventStoryTitle(nint data, List<NavigationNode>? navigation, SceneFields fields)
    {
        if (navigation is not { Count: >= 3 } ||
            navigation[^2].Presenter != ScreenIds.StoryWindow ||
            navigation[^1].Presenter != ScreenIds.StoryPlayerScreen ||
            navigation[^3] is not { Presenter: ScreenIds.HighScoreRushEventTopScreen } source ||
            ReadScalarField(data, "<AdvAssetName>k__BackingField") is not string asset || string.IsNullOrWhiteSpace(asset))
            return null;

        var link = ReadObjectGetter(source.Instance, "GetHighScoreRushEventAdvLinkData");
        if (ReadObjectTypeName(link) != "Campus.OutGame.StoryPlayerScreenLinkData")
            return null;
        var expected = ReadObjectField(link, "<Story>k__BackingField");
        return ReadObjectTypeName(expected) == "Campus.OutGame.Data.CustomStoryData" &&
            string.Equals(ReadScalarField(expected, "<AdvAssetName>k__BackingField") as string, asset, StringComparison.Ordinal)
                ? ReadHighScoreEventTitle(source.Instance, fields.UserDataManager, fields.Masters.ProduceHighScore) : null;
    }

    private static string? ReadHighScoreEventTitle(nint presenter, nint managerField, nint masterGetter)
    {
        if (managerField == 0 || masterGetter == 0)
            return null;
        var parameter = ReadObjectField(presenter, "_param");
        if (ReadObjectTypeName(parameter) != "Campus.OutGame.HighScoreEventTopTransitionParam")
            return null;
        var info = ReadObjectField(parameter, "<TopInfo>k__BackingField");
        if (ReadObjectTypeName(info) != "Campus.Common.Proto.Client.Api.ProduceHighScoreGetResponse" ||
            ReadScalarField(info, "consumptionItemId_") is not string { Length: > 0 } itemId ||
            ReadScalarField(info, "startTime_") is not long start ||
            ReadScalarField(info, "endTime_") is not long end)
            return null;

        var entry = FindCachedEvent(managerField, candidate =>
            string.Equals(ReadScalarField(candidate, "itemId_") as string, itemId, StringComparison.Ordinal) &&
            ReadScalarField(candidate, "startTime_") is long eventStart && eventStart == start &&
            ReadScalarField(candidate, "endTime_") is long eventEnd && eventEnd == end);
        if (ReadScalarField(entry, "eventId_") is not string eventId || string.IsNullOrWhiteSpace(eventId))
            return null;
        var master = ReadMasterEntry(masterGetter, eventId, "ProduceHighScore");
        return ReadScalarField(master, "name_") is string name && !string.IsNullOrWhiteSpace(name) ? name : null;
    }
}
