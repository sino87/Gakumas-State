namespace Doorstop;

public static partial class Entrypoint
{
    private const int TrailEventType = 13;

    private static (string? EventTitle, string? PageTitle) ReadEventPageTitles(
        WindowPath window, ReadOnlySpan<NavigationNode> navigation, SceneFields fields)
    {
        var isEventPage = !navigation.IsEmpty && NavigationScope.GetMenuSection(navigation[0].Presenter) == GameMenuSection.Event;
        string? eventTitle = null;
        string? currentPageTitle = null;
        if (isEventPage)
        {
            for (var index = navigation.Length - 1; index >= 0; index--)
            {
                var (isEvent, title) = ReadEventPageModelTitle(navigation[index].Instance, fields);
                if (!isEvent)
                    continue;
                eventTitle = title;
                currentPageTitle = index == navigation.Length - 1 ? title : null;
                break;
            }
        }
        else
            eventTitle = ReadEventTitle(window.Current);

        var pageTitle = ReadOverlayTitle(ReadObjectField(ReadObjectField(window.Current, "_view"), "_overlayTitleView")) ??
            (window.Presenter switch
            {
                ScreenIds.PanelMissionScreen or ScreenIds.TrailEventTopScreen or ScreenIds.TrailCharacterListScreen =>
                    isEventPage ? currentPageTitle : ReadEventPageModelTitle(window.Current, fields).Title,
                ScreenIds.HighScoreRushEventTopScreen or ScreenIds.ResearchEventTopScreen => eventTitle,
                _ => null,
            });
        return (eventTitle, pageTitle);
    }

    private static (bool IsEvent, string? Title) ReadEventPageModelTitle(IntPtr presenter, SceneFields fields)
    {
        var model = ReadObjectField(presenter, "_model");
        string? title;
        switch (ReadObjectTypeName(model))
        {
            case "Campus.OutGame.StoryEventTopScreenModel":
                title = ReadScalarGetter(model, "get_Title") as string;
                break;
            case "Campus.OutGame.TrailEventTopScreenModel":
                title = ReadScalarField(model, "<Name>k__BackingField") as string;
                break;
            case "Campus.OutGame.TrailCharacterListScreenModel":
                var trail = FindCachedEvent(fields.UserDataManager,
                    candidate => ReadScalarField(candidate, "eventType_") is int eventType && eventType == TrailEventType);
                title = ReadScalarField(trail, "eventName_") as string;
                break;
            case "Campus.OutGame.PanelMissionScreenModel":
                var group = ReadObjectField(model, "<MissionPanelSheetGroup>k__BackingField");
                title = ReadObjectTypeName(group) == "Campus.Common.Proto.Client.Master.MissionPanelSheetGroup"
                    ? ReadScalarField(group, "name_") as string : null;
                break;
            case "Campus.OutGame.HighScoreRushEventTopScreenModel":
                title = ReadHighScoreEventTitle(presenter, fields.UserDataManager, fields.Masters.ProduceHighScore);
                break;
            case "Campus.OutGame.ResearchEventTopScreenModel":
                title = ReadCachedEventTitle(fields.UserDataManager,
                    ReadScalarField(model, "<ResearchId>k__BackingField") as string);
                break;
            default:
                return (false, null);
        }
        return (true, string.IsNullOrWhiteSpace(title) ? null : title);
    }

    private static IntPtr FindCachedEvent(IntPtr managerField, Func<IntPtr, bool> matches)
    {
        if (managerField == IntPtr.Zero)
            return IntPtr.Zero;
        var manager = il2cpp_field_get_value_object(managerField, IntPtr.Zero);
        var events = ReadObjectField(ReadObjectField(manager, "_apiResponseCacheData"), "<Events>k__BackingField");
        if (ReadObjectTypeName(events) != "Google.Protobuf.Collections.RepeatedField`1" ||
            ReadScalarField(events, "count") is not int count ||
            ReadReferenceArray(ReadObjectField(events, "array"), count, MaxReferenceCollectionSize) is not { } entries)
            return IntPtr.Zero;

        var match = IntPtr.Zero;
        foreach (var entry in entries)
        {
            if (ReadObjectTypeName(entry) != "Campus.Common.Proto.Client.Common.Event" || !matches(entry))
                continue;
            if (match != IntPtr.Zero)
                return IntPtr.Zero;
            match = entry;
        }
        return match;
    }

    private static string? ReadCachedEventTitle(IntPtr managerField, string? eventId)
    {
        if (string.IsNullOrWhiteSpace(eventId))
            return null;
        var entry = FindCachedEvent(managerField, candidate =>
            string.Equals(ReadScalarField(candidate, "eventId_") as string, eventId, StringComparison.Ordinal));
        var title = ReadScalarField(entry, "eventName_") as string;
        return string.IsNullOrWhiteSpace(title) ? null : title;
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
