namespace GakumasGameState;

public enum GameScreenSection
{
    MainStory,
    IdolStory,
    SupportStory,
    EventStory,
    ProduceDeck,
    SkillCardSwitch,
    SkillCardSkin,
    Memory,
    SupportCard,
    IdolTraining,
    ProducerRanking,
    Tower,
    Contest,
    Tops,
}

public static class ScreenCatalog
{
    public static GameScreenKind GetKind(string? presenter) => GetDefinition(presenter).Kind;

    public static GameScreenSection? GetSection(string? presenter) => GetDefinition(presenter).Section;

    public static GameScreenSection? GetStorySection(GameScreen? screen)
    {
        if (screen is null)
            return null;
        var section = StorySection(screen.Presenter);
        if (section is not null || !screen.Path.Contains(ScreenIds.StoryWindow))
            return section;
        var stack = screen.GetActiveNavigationStack();
        for (var index = stack.Count - 1; index >= 0; index--)
        {
            section = StorySection(stack[index]);
            if (section is not null)
                return section;
        }
        return null;
    }

    private static GameScreenSection? StorySection(string? presenter)
    {
        var section = GetSection(presenter);
        return section is GameScreenSection.MainStory or GameScreenSection.IdolStory or GameScreenSection.SupportStory or GameScreenSection.EventStory
            ? section : null;
    }

    public static GameScreenSection? GetContestSection(GameScreen? screen)
    {
        if (screen is null)
            return null;
        var section = ContestSection(screen.Presenter);
        if (section is not null)
            return section;
        var stack = screen.GetActiveNavigationStack();
        for (var index = stack.Count - 1; index >= 0; index--)
        {
            section = ContestSection(stack[index]);
            if (section is not null)
                return section;
        }
        return null;
    }

    private static GameScreenSection? ContestSection(string? presenter)
    {
        var section = GetSection(presenter);
        return section is GameScreenSection.ProducerRanking or GameScreenSection.Tower or GameScreenSection.Contest or GameScreenSection.Tops ? section : null;
    }

    public static GameScreenKind GetTopsPageKind(GameScreen screen)
    {
        if (TopsScreenCatalog.GetKind(screen.Presenter) is { } current)
            return current;
        var stack = screen.GetActiveNavigationStack();
        for (var index = stack.Count - 1; index >= 0; index--)
        {
            if (TopsScreenCatalog.GetKind(stack[index]) is { } kind)
                return kind;
        }
        return GameScreenKind.Unknown;
    }

    public static GameScreenSection? GetIdolSection(GameScreen? screen)
    {
        if (screen is null)
            return null;
        var stack = screen.GetActiveNavigationStack();
        for (var index = stack.Count - 1; index >= 0; index--)
        {
            var section = GetSection(stack[index]);
            if (section is GameScreenSection.ProduceDeck or GameScreenSection.SkillCardSwitch or GameScreenSection.SkillCardSkin or
                GameScreenSection.Memory or GameScreenSection.SupportCard or GameScreenSection.IdolTraining)
                return section;
            if (stack[index] == ScreenIds.CardIdolCardDetailScreen && screen.NavigationHomePage == HomePage.Idol &&
                index >= 2 && stack[index - 1] == ScreenIds.CardWindow && stack[index - 2] == ScreenIds.HomeTopScreen)
                return GameScreenSection.IdolTraining;
        }
        return null;
    }

    public static bool IsProducePreparation(GameScreen screen)
    {
        var isPreparationScreen = screen.Kind is GameScreenKind.ProduceScenarioSelection or GameScreenKind.ProduceIdolSelection
            or GameScreenKind.ProduceSupportCardSelection or GameScreenKind.ProduceSupportCardList
            or GameScreenKind.ProduceMemorySelection or GameScreenKind.ProduceSetup;
        if (!isPreparationScreen && !screen.Path.Any(presenter => presenter is ScreenIds.ProducePrepareWindow
            or ScreenIds.CardWindow or ScreenIds.MemoryWindow))
            return false;

        var stack = screen.GetActiveNavigationStack();
        for (var index = stack.Count - 1; index >= 0; index--)
        {
            switch (stack[index])
            {
                case ScreenIds.ProduceDeckTemplateListScreen:
                case ScreenIds.ProduceDeckTemplateEditScreen:
                case ScreenIds.ProduceRankingTopScreen:
                case ScreenIds.ProduceRankingListScreen:
                    return false;
                case ScreenIds.ProduceTopScreen:
                case ScreenIds.ProduceIdolSelectScreen:
                case ScreenIds.ProduceStartScreen:
                    return true;
            }
        }

        return isPreparationScreen;
    }

    private static (GameScreenKind Kind, GameScreenSection? Section) GetDefinition(string? presenter) =>
        TopsScreenCatalog.GetKind(presenter) is { } topsKind ? (topsKind, GameScreenSection.Tops) : presenter switch
    {
        ScreenIds.AuditionBattleStartScreen =>
            (GameScreenKind.ProduceAuditionStart, null),
        ScreenIds.ContestHistoryResultScreen =>
            (GameScreenKind.ContestHistoryResult, GameScreenSection.Contest),
        ScreenIds.ContestMatchResultScreen =>
            (GameScreenKind.ContestStageResult, null),
        ScreenIds.ContestPreparationScreen =>
            (GameScreenKind.ContestPreparation, null),
        ScreenIds.ContestTotalResultScreen =>
            (GameScreenKind.ContestMatchResult, GameScreenSection.Contest),
        ScreenIds.AuditionBattleResultScreen =>
            (GameScreenKind.AuditionResult, null),
        ScreenIds.ExamScreen =>
            (GameScreenKind.Exam, null),
        ScreenIds.LiveLoading =>
            (GameScreenKind.LiveReady, null),
        ScreenIds.ProduceResultScreen or
        ScreenIds.ProduceResultLastHifScreen or
        ScreenIds.ProduceResultLastNiaScreen or
        ScreenIds.ProduceResultLastScreen =>
            (GameScreenKind.ProduceResult, null),
        ScreenIds.ProduceAuditionSelectScreen =>
            (GameScreenKind.ProduceAuditionSelection, null),
        ScreenIds.ProduceEvaluateScreen =>
            (GameScreenKind.ProduceEvaluation, null),
        ScreenIds.ProduceBeforeLiveEvaluateHifScreen =>
            (GameScreenKind.ProduceBeforeLiveEvaluation, null),
        ScreenIds.ScheduleEventScreen =>
            (GameScreenKind.ProduceScheduleEvent, null),
        ScreenIds.ScheduleIntervalScreen =>
            (GameScreenKind.ProduceInterval, null),
        ScreenIds.ScheduleScreen =>
            (GameScreenKind.ProduceActionSelection, null),
        ScreenIds.ScheduleBusinessScreen =>
            (GameScreenKind.ProduceBusiness, null),
        ScreenIds.ScheduleCustomizeScreen =>
            (GameScreenKind.ProduceCustomize, null),
        ScreenIds.ScheduleOpenLessonScreen =>
            (GameScreenKind.ProduceOpenLesson, null),
        ScreenIds.ScheduleSelfLessonScreen =>
            (GameScreenKind.ProduceSelfLesson, null),
        ScreenIds.AchievementIdolListScreen =>
            (GameScreenKind.AchievementIdolDetail, null),
        ScreenIds.AchievementTopScreen =>
            (GameScreenKind.AchievementTop, null),
        ScreenIds.AchievementIdolScreen =>
            (GameScreenKind.AchievementIdolSelection, null),
        ScreenIds.AuditionBattleResultHifScreen =>
            (GameScreenKind.HifAuditionResult, null),
        ScreenIds.CardIdolCardDetailScreen =>
            (GameScreenKind.IdolCardDetail, null),
        ScreenIds.CardIdolCardListScreen =>
            (GameScreenKind.Unknown, GameScreenSection.IdolTraining),
        ScreenIds.CardSupportCardDetailScreen =>
            (GameScreenKind.SupportCardDetail, null),
        ScreenIds.CardSupportCardListScreen =>
            (GameScreenKind.SupportCardList, GameScreenSection.SupportCard),
        ScreenIds.IdolDearnessLevelListScreen =>
            (GameScreenKind.IdolDearnessMap, null),
        ScreenIds.IdolDearnessTopScreen =>
            (GameScreenKind.IdolDearnessTop, null),
        ScreenIds.MediaComicScreen =>
            (GameScreenKind.MediaComicList, null),
        ScreenIds.MediaFourPanelComicScreen =>
            (GameScreenKind.MediaFourPanelComicList, null),
        ScreenIds.MediaMoviePlayScreen =>
            (GameScreenKind.MediaMoviePlayback, null),
        ScreenIds.MediaMovieScreen =>
            (GameScreenKind.MediaMovieList, null),
        ScreenIds.MediaTopScreen =>
            (GameScreenKind.MediaTop, null),
        ScreenIds.MemoryListScreen or
        ScreenIds.SelectionMemoryListScreen =>
            (GameScreenKind.Unknown, GameScreenSection.Memory),
        ScreenIds.MusicPlayerScreen =>
            (GameScreenKind.MusicPlayer, null),
        ScreenIds.PictureBookLiveSelectScreen =>
            (GameScreenKind.LiveSongSelection, null),
        ScreenIds.ProduceCardConvertWindow =>
            (GameScreenKind.Unknown, GameScreenSection.SkillCardSwitch),
        ScreenIds.ProduceCardSkinWindow =>
            (GameScreenKind.Unknown, GameScreenSection.SkillCardSkin),
        ScreenIds.ProduceDeckTemplateEditScreen or
        ScreenIds.ProduceDeckTemplateListScreen =>
            (GameScreenKind.Unknown, GameScreenSection.ProduceDeck),
        ScreenIds.ProduceIdolSelectScreen =>
            (GameScreenKind.ProduceIdolSelection, null),
        ScreenIds.ProduceMemorySelectScreen =>
            (GameScreenKind.ProduceMemorySelection, null),
        ScreenIds.ProduceStartScreen =>
            (GameScreenKind.ProduceSetup, null),
        ScreenIds.ProduceSupportCardSelectListScreen =>
            (GameScreenKind.ProduceSupportCardList, null),
        ScreenIds.ProduceSupportCardSelectScreen =>
            (GameScreenKind.ProduceSupportCardSelection, null),
        ScreenIds.ProduceTopScreen =>
            (GameScreenKind.ProduceScenarioSelection, null),
        ScreenIds.ProducerRankingCharacterDetailScreen =>
            (GameScreenKind.ProducerRankingCharacterDetail, GameScreenSection.ProducerRanking),
        ScreenIds.ProducerRankingCharacterRankingScreen =>
            (GameScreenKind.ProducerRankingCharacterList, GameScreenSection.ProducerRanking),
        ScreenIds.ProducerRankingTopScreen or
        ScreenIds.ProducerRankingWindow =>
            (GameScreenKind.Unknown, GameScreenSection.ProducerRanking),
        ScreenIds.PvpRateBattleConfirmScreen =>
            (GameScreenKind.ContestMatchConfirm, GameScreenSection.Contest),
        ScreenIds.PvpRateMatchHistoryScreen =>
            (GameScreenKind.ContestMatchHistory, GameScreenSection.Contest),
        ScreenIds.PvpRateSlotEditScreen =>
            (GameScreenKind.ContestSlotEdit, GameScreenSection.Contest),
        ScreenIds.PvpRateTopScreen =>
            (GameScreenKind.Contest, GameScreenSection.Contest),
        ScreenIds.PvpRateUnitEditScreen =>
            (GameScreenKind.ContestUnitEdit, GameScreenSection.Contest),
        ScreenIds.PvpRateWindow =>
            (GameScreenKind.Unknown, GameScreenSection.Contest),
        ScreenIds.StoryCampaignListScreen or
        ScreenIds.StoryCampaignSectionScreen or
        ScreenIds.StoryEventListScreen =>
            (GameScreenKind.Unknown, GameScreenSection.EventStory),
        ScreenIds.StoryEventSectionScreen =>
            (GameScreenKind.EventStory, GameScreenSection.EventStory),
        ScreenIds.StoryIdolListScreen or
        ScreenIds.StoryIdolScreen =>
            (GameScreenKind.Unknown, GameScreenSection.IdolStory),
        ScreenIds.StoryIdolSupportCardDetailScreen or
        ScreenIds.StoryIdolSupportCardScreen =>
            (GameScreenKind.Unknown, GameScreenSection.SupportStory),
        ScreenIds.StoryMainChapterScreen or
        ScreenIds.StoryMainPartScreen or
        ScreenIds.StoryMainSectionScreen =>
            (GameScreenKind.Unknown, GameScreenSection.MainStory),
        ScreenIds.TowerBattleConfirmScreen =>
            (GameScreenKind.TowerBattleConfirm, GameScreenSection.Tower),
        ScreenIds.TowerResultScreen =>
            (GameScreenKind.TowerResult, GameScreenSection.Tower),
        ScreenIds.TowerStageRankingTopScreen =>
            (GameScreenKind.TowerStageRankingTop, GameScreenSection.Tower),
        ScreenIds.TowerStageScreen =>
            (GameScreenKind.TowerStage, GameScreenSection.Tower),
        ScreenIds.TowerTopScreen =>
            (GameScreenKind.TowerTop, GameScreenSection.Tower),
        ScreenIds.TowerWindow =>
            (GameScreenKind.Unknown, GameScreenSection.Tower),
        ScreenIds.TrailCharacterListScreen =>
            (GameScreenKind.TrailCharacterList, null),
        ScreenIds.WorkSelectScreen =>
            (GameScreenKind.WorkSelection, null),
        ScreenIds.WorkTopScreen =>
            (GameScreenKind.WorkTop, null),
        ScreenIds.PhotographyPhotoContent =>
            (GameScreenKind.PhotographyCapture, null),
        ScreenIds.PhotographySettingContent =>
            (GameScreenKind.PhotographySettings, null),
        _ => (GameScreenKind.Unknown, null),
    };
}
