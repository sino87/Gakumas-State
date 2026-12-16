namespace GakumasGameState;

#if GAKUMAS_PROBE
internal enum GameMenuSection
#else
public enum GameMenuSection
#endif
{
    Profile,
    Friends,
    BusinessCard,
    Circle,
    Achievements,
    Inventory,
    Shop,
    PictureBook,
    Wardrobe,
    Photography,
    PhotoAlbum,
    Music,
    Roster,
    Media,
    Help,
    Settings,
    LivePhotography,
    IdolPhotography,
    IdolDearness,
    Work,
    Event,
}

internal static class NavigationScope
{
    public static int FindStart<T>(IReadOnlyList<T> stack, Func<T, string> getPresenter, int? endExclusive = null)
    {
        for (var index = (endExclusive ?? stack.Count) - 1; index > 0; index--)
        {
            if (IsRoot(getPresenter(stack[index])))
                return index;
        }

        return 0;
    }

    private static bool IsRoot(string presenter) => presenter is
        ScreenIds.HomeTopScreen or
        ScreenIds.ProducePrepareWindow or
        ScreenIds.ProduceCardConvertWindow or
        ScreenIds.ProduceCardSkinWindow or
        ScreenIds.StoryWindow or
        ScreenIds.ProducerRankingWindow or
        ScreenIds.TowerWindow or
        ScreenIds.PvpRateWindow or
        ScreenIds.RefinePrepareWindow or
        ScreenIds.GashaWindow || GetMenuSection(presenter) is not null;

    public static GameMenuSection? GetMenuSection(string? presenter) => presenter switch
    {
        ScreenIds.ProfileWindow => GameMenuSection.Profile,
        ScreenIds.FriendWindow => GameMenuSection.Friends,
        ScreenIds.MeishiWindow => GameMenuSection.BusinessCard,
        ScreenIds.GuildWindow => GameMenuSection.Circle,
        ScreenIds.AchievementWindow => GameMenuSection.Achievements,
        ScreenIds.ItemWindow => GameMenuSection.Inventory,
        ScreenIds.ShopWindow => GameMenuSection.Shop,
        ScreenIds.PictureBookProduceCollectionScreen => GameMenuSection.PictureBook,
        ScreenIds.CostumeWindow => GameMenuSection.Wardrobe,
        ScreenIds.PhotographyPrepareWindow => GameMenuSection.Photography,
        ScreenIds.PhotoAlbumWindow => GameMenuSection.PhotoAlbum,
        ScreenIds.MusicWindow => GameMenuSection.Music,
        ScreenIds.RosterWindow => GameMenuSection.Roster,
        ScreenIds.MediaWindow => GameMenuSection.Media,
        ScreenIds.SettingWindow => GameMenuSection.Settings,
        ScreenIds.IdolDearnessWindow => GameMenuSection.IdolDearness,
        ScreenIds.WorkWindow => GameMenuSection.Work,
        ScreenIds.StoryEventWindow or
        ScreenIds.TrailEventWindow or
        ScreenIds.HighScoreRushEventWindow or
        ScreenIds.ResearchEventWindow or
        ScreenIds.PanelMissionScreen => GameMenuSection.Event,
        _ => null,
    };
}
