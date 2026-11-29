namespace Doorstop;

public static partial class Entrypoint
{
    private static string? ReadEventPageTitle(ReadOnlySpan<NavigationNode> navigation)
    {
        for (var index = navigation.Length - 1; index >= 0; index--)
        {
            var (isEvent, title) = ReadEventPageModelTitle(navigation[index].Instance);
            if (isEvent)
                return title;
        }
        return null;
    }

    private static (bool IsEvent, string? Title) ReadEventPageModelTitle(IntPtr presenter)
    {
        var model = ReadObjectField(presenter, "_model");
        string? title;
        switch (ReadObjectTypeName(model))
        {
            case "Campus.OutGame.StoryEventTopScreenModel":
                title = ReadScalarGetter(model, "get_Title") as string;
                break;
            case "Campus.OutGame.TrailEventTopScreenModel":
                title = ReadTrailEventTitle(presenter);
                break;
            case "Campus.OutGame.PanelMissionScreenModel":
                title = ReadPanelMissionTitle(presenter);
                break;
            default:
                return (false, null);
        }
        return (true, string.IsNullOrWhiteSpace(title) ? null : title);
    }

    private static string? ReadEventTitle(IntPtr presenter, string? storyId = null)
    {
        if (ReadObjectTypeName(presenter) is not
            (ScreenIds.StoryEventSectionScreen or ScreenIds.StoryCampaignSectionScreen))
            return null;

        var model = ReadObjectField(presenter, "_model");
        if (ReadObjectTypeName(model) is "Campus.OutGame.UnitStoryEventSectionScreenModel" or
            "Campus.OutGame.UnitStoryCampaignSectionScreenModel")
            return ReadUnitEventTitle(ReadObjectField(model, "_unitStoryEventStoryGroup"), storyId);

        var eventGroup = ReadObjectField(model, "_eventStoryGroup");
        var title = ReadScalarField(eventGroup, "<Title>k__BackingField") as string;
        if (string.IsNullOrWhiteSpace(title))
            return null;

        var storyGroup = ReadObjectField(eventGroup, "<StoryGroup>k__BackingField");
        return storyId is null || ContainsRepeatedString(ReadObjectField(storyGroup, "storyIds_"), storyId) ? title : null;
    }

    private static string? ReadUnitEventTitle(IntPtr group, string? storyId)
    {
        if (ReadObjectTypeName(group) != "Campus.Common.Data.UnitStoryEventStoryGroup")
            return null;

        if (storyId is not null)
        {
            var stories = ReadReferenceCollection(ReadObjectGetter(group, "GetStories"));
            if (stories is null || !stories.Any(story =>
                ReadObjectTypeName(story) == "Campus.Common.Proto.Client.Master.Story" &&
                string.Equals(ReadScalarField(story, "id_") as string, storyId, StringComparison.Ordinal)))
                return null;
        }

        var title = ReadScalarGetter(group, "get_Title") as string;
        return string.IsNullOrWhiteSpace(title) ? null : title;
    }
}
