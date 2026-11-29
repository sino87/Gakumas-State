namespace GakumasGameState;

public sealed record GameState(string? ScenePresenter, GameScreen? Screen, ProduceProgress? Progress, LivePlayback? Live = null)
{
    public InGameMode? InGameMode { get; init; }
    public GameMenuSection? MenuSection => GameMenu.GetSection(this);
    public ProduceAuditionClear? ClearedProduceAudition
    {
        get
        {
            if (SceneKind != GameSceneKind.Produce || Progress is not { } progress)
                return null;
            if (Screen?.AuditionResult is { IsWin: true } result && IsAudition(result.Kind))
                return new(result.Kind, progress.AuditionName);
            if (Screen?.Kind != GameScreenKind.ProduceScheduleEvent || progress.NextAudition is not { Kind: var next } ||
                (ProduceAuditionKind?)progress.StepType is not { } previous || !IsAudition(previous) || !IsAudition(next) || (int)next <= (int)previous)
                return null;

            return new(previous, progress.PreviousAuditionName);
        }
    }

    private static bool IsAudition(ProduceAuditionKind kind) =>
        kind is ProduceAuditionKind.Mid1 or ProduceAuditionKind.Mid2 or ProduceAuditionKind.Final;

    public GameSceneKind SceneKind => ScenePresenter switch
    {
        ScreenIds.OutGameScene => GameSceneKind.OutGame,
        ScreenIds.ProduceScene when InGameMode == GakumasGameState.InGameMode.Produce => GameSceneKind.Produce,
        ScreenIds.ProduceScene when InGameMode == GakumasGameState.InGameMode.Contest => GameSceneKind.Contest,
        ScreenIds.ProduceScene when InGameMode == GakumasGameState.InGameMode.Seminar => GameSceneKind.Seminar,
        ScreenIds.ProduceScene when InGameMode == GakumasGameState.InGameMode.Tower => GameSceneKind.Tower,
        ScreenIds.LiveScene => GameSceneKind.Live,
        ScreenIds.PhotographyScene => GameSceneKind.Photography,
        _ => GameSceneKind.Unknown,
    };
}

public sealed record GameScreen(
    string? Presenter, HomePage? HomePage, StoryPlayback? Story, string? EventTitle = null,
    GashaSelection? Gasha = null, IdolCardDetails? IdolCard = null, SupportCardDetails? SupportCard = null)
{

    public string? Id => Presenter == ScreenIds.HomeTopScreen && HomePage is { } page ? $"{Presenter}#{page}" : Presenter;
    public IReadOnlyList<string> Path { get; init; } = [];
    public IReadOnlyList<string>? NavigationStack { get; init; }
    public HomePage? NavigationHomePage { get; init; }
    public string? NavigationCharacterId { get; init; }
    public string? NavigationCharacterName { get; init; }
    public string? PreviousPresenter { get; init; }
    public string? Title { get; init; }
    public ScreenOverlay? Overlay { get; init; }
    public string? ForegroundTitle => Overlay is { } overlay ? overlay.Title : Title;
    public bool IsGashaTabChild { get; init; }
    public IdolStorySelection? IdolStory { get; init; }
    public ContestSlotDetails? ContestSlot { get; init; }
    public IReadOnlyList<ContestSlotDetails>? ContestLineup { get; init; }
    public ContestResult? ContestResult { get; init; }
    public ProduceSetup? ProduceSetup { get; init; }
    public ProduceScenario? ProducePreparationScenario { get; init; }
    public AuditionResult? AuditionResult { get; init; }
    public MusicPlayerState? MusicPlayer { get; init; }
    public MediaTopDetails? MediaTop { get; init; }
    public MediaMoviePlayback? MediaMoviePlayback { get; init; }
    public LiveReadyDetails? LiveReady { get; init; }
    public PhotographyLayout? Photography { get; init; }
    public ProducerRankingDetails? ProducerRanking { get; init; }
    public ProducerRankingList? ProducerRankingList { get; init; }
    public ExamReplayDetails? ExamReplay { get; init; }
    public TowerStageDetails? Tower { get; init; }
    public TowerStageRanking? TowerStageRanking { get; init; }
    public TowerChallengeDetails? TowerChallenge { get; init; }
    public TowerResultDetails? TowerResult { get; init; }
    public string? SeminarName { get; init; }
    public AchievementIdolDetails? AchievementIdol { get; init; }
    public IdolDearnessMapDetails? IdolDearnessMap { get; init; }

    public IReadOnlyList<string> GetActiveNavigationStack()
    {
        if (NavigationStack is not { Count: > 0 } stack)
            return [];
        var start = NavigationScope.FindStart(stack, static presenter => presenter);
        return start == 0 ? stack : stack.Skip(start).ToArray();
    }

    public GameScreenKind Kind => Presenter switch
    {
        ScreenIds.HomeTopScreen => HomePage switch
        {
            GakumasGameState.HomePage.Home => GameScreenKind.Home,
            GakumasGameState.HomePage.Idol => GameScreenKind.Idol,
            GakumasGameState.HomePage.Story => GameScreenKind.StoryList,
            GakumasGameState.HomePage.Pvp => GameScreenKind.Contest,
            GakumasGameState.HomePage.Gasha => GameScreenKind.Gasha,
            _ => GameScreenKind.Unknown,
        },
        ScreenIds.StoryPlayerScreen when Story is not null => GameScreenKind.StoryPlayback,
        ScreenIds.ExamScreen when ExamReplay is not null => GameScreenKind.ExamReplay,
        ScreenIds.ExamScreen when TowerChallenge is not null => GameScreenKind.TowerExam,
        _ => ScreenCatalog.GetKind(Presenter),
    };
}

public enum GameSceneKind
{
    Unknown,
    OutGame,
    Produce,
    Live,
    Contest,
    Photography,
    Tower,
    Seminar,
}

public enum InGameMode
{
    Produce = 0,
    Contest = 1,
    Seminar = 2,
    Tower = 3,
    Angya = 4,
    Tour = 5,
    Competition = 6,
    Refine = 7,
}

public enum GameScreenKind
{
    Unknown,
    Home,
    Idol,
    StoryList,
    StoryPlayback,
    EventStory,
    Contest,
    Gasha,
    LiveSongSelection,
    IdolCardDetail,
    SupportCardList,
    SupportCardDetail,
    ContestUnitEdit,
    ContestMatchHistory,
    ContestSlotEdit,
    ContestMatchConfirm,
    ContestPreparation,
    ContestStageResult,
    ContestMatchResult,
    ContestHistoryResult,
    ProduceSetup,
    ProduceScenarioSelection,
    ProduceIdolSelection,
    ProduceSupportCardSelection,
    ProduceSupportCardList,
    ProduceMemorySelection,
    ProduceActionSelection,
    ProduceBusiness,
    ProduceSelfLesson,
    ProduceOpenLesson,
    ProduceAuditionSelection,
    ProduceCustomize,
    Exam,
    AuditionResult,
    PhotographySettings,
    PhotographyCapture,
    MusicPlayer,
    LiveReady,
    ProducerRankingCharacterDetail,
    ExamReplay,
    ProducerRankingCharacterList,
    TowerTop,
    TowerStage,
    TowerStageRankingTop,
    TowerBattleConfirm,
    TowerExam,
    TowerResult,
    AchievementTop,
    AchievementIdolSelection,
    AchievementIdolDetail,
    IdolDearnessMap,
    IdolDearnessTop,
    WorkTop,
    WorkSelection,
    ProduceInterval,
    HifAuditionResult,
    ProduceAuditionStart,
    ProduceEvaluation,
    ProduceResult,
    ProduceScheduleEvent,
    MediaTop,
    MediaMovieList,
    MediaComicList,
    MediaFourPanelComicList,
    MediaMoviePlayback,
}

public sealed record MediaTopDetails(
    MediaCategory? Movie, MediaCategory? Comic, MediaCategory? FourPanelComic, IReadOnlyList<MediaExternalLink>? ExternalLinks);

public sealed record MediaCategory(bool? CanOpenList, IReadOnlyList<MediaPreview>? Previews);

public sealed record MediaPreview(string Id, string? Name, string? ExternalUrl);

public sealed record MediaExternalLink(string Id, string Url);

public sealed record MediaMoviePlayback(
    string? AssetId, string? Id, string? Title, MediaMoviePlaybackStatus? Status,
    double? PositionSeconds, double? DurationSeconds);

public enum MediaMoviePlaybackStatus
{
    Preparing = 1,
    Ready,
    Playing,
    Paused,
    Ended,
    Stopped,
}

public sealed record AchievementIdolDetails(string CharacterId, string? CharacterName);

public sealed record IdolDearnessMapDetails(
    string CharacterId, string? CharacterName, int? CurrentLevel, int? MaxLevel, int? SelectedStep)
{
    public string? DisplayedCharacterName { get; init; }
    public string? LevelText { get; init; }
}

public sealed record ScreenOverlay(string Id, string? Title)
{
    public ProducerRankingEntryDetail? ProducerRankingEntry { get; init; }
    public ProduceHistoryDetails? ProduceHistory { get; init; }
}

public sealed record ProducerRankingDetails(
    string CharacterId, string? CharacterName, string? SeasonId, string? SeasonName,
    int? Rank, long? Points, int? BestProduceScore);

public sealed record ProducerRankingList(
    string CharacterId, string? CharacterName, string? SeasonId, string? SeasonName,
    IReadOnlyList<ProducerRankingEntry>? Entries, ProducerRankingEntry? OwnEntry);

public sealed record ProducerRankingEntry(int Rank, long Points, string? PlayerName, bool IsSelf);

public sealed record ProducerRankingEntryDetail(
    string CharacterId, int Rank, long Points, string? PlayerName, int? BestProduceScore);

public sealed record ProduceHistoryDetails(
    string ProduceId, ProduceScenario? Scenario, IdolCardDetails? IdolCard, int? Score, int? Grade,
    bool? IsSelf, bool? CanReplay, ExamReplayOrigin? Origin, IReadOnlyList<ProduceHistoryAudition>? Auditions);

public sealed record ProduceHistoryAudition(int StepType, int? Round, string? RoundName, int? Rank, int? Score);

public sealed record TowerStageDetails(
    string TowerId, string? Title, string CharacterId, string? CharacterName,
    int? FocusedFloor, int? LatestFloor, int? FloorCount, int? EarnedStars, int? MaxStars);

public sealed record TowerStageRanking(
    string TowerId, string CharacterId, string? CharacterName, int Floor, string? FloorLabel,
    string? SeasonPeriod, bool? IsCurrentSeason, bool? OnlyOwnedCards, IReadOnlyList<TowerCardRanking>? Cards);

public sealed record TowerCardRanking(
    IdolCardDetails IdolCard, bool? IsOwned, bool? IsInSeason, int? PersonalRank, long? PersonalBestScore,
    IReadOnlyList<TowerRankingEntry>? Entries);

public sealed record TowerRankingEntry(int Rank, long Score, string? PlayerName);

public sealed record TowerChallengeDetails(
    string TowerId, int Floor, string? CharacterId, string? CharacterName, IdolCardDetails? IdolCard,
    int? TotalTurns, int? CurrentTurn, int? RemainingTurns, TowerChallengePreparation? Preparation);

public sealed record TowerChallengePreparation(
    int? MainMemoryPower, IReadOnlyList<TowerSubMemory>? SubMemories, int? Vocal, int? Dance, int? Visual, int? Stamina);

public sealed record TowerSubMemory(int SlotIndex, IdolCardDetails IdolCard, int? Power);

public sealed record TowerResultDetails(
    string TowerId, int Floor, IdolCardDetails? IdolCard, bool IsWin, int Score, int? BattleRank,
    int? ClearRank, int? MaxClearRank, TowerResultPhase? Phase, IReadOnlyList<TowerResultStanding>? Standings);

public enum TowerResultPhase
{
    Score = 1,
    ClearRank = 2,
}

public sealed record TowerResultStanding(int Rank, int Score, bool IsPlayer, string? Name);

public sealed record PhotographyLayout(
    PhotographySelection? Location, PhotographyTimeOfDay? TimeOfDay, int? SelectedCamera, bool? IsVertical,
    IReadOnlyList<PhotographyIdolSlot>? IdolSlots);

public sealed record PhotographySelection(string Id, string? Name);

public sealed record PhotographyIdolSlot(
    int SlotIndex, PhotographySelection? Idol, PhotographySelection? BodyCostume, PhotographySelection? HeadCostume);

public enum PhotographyTimeOfDay
{
    Unknown = 0,
    Morning = 1,
    Noon = 2,
    Evening = 3,
    Night = 4,
}

public sealed record LiveReadyDetails(
    string? MusicId, string? MasterTitle, string? CharacterId, string? CharacterName,
    string? MusicDescription, string? IdolCardId, string? EnvironmentId, LiveType? LiveType)
{
    public string? MasterDisplayTitle { get; init; }
    public string? DisplayedTitle { get; init; }
    public string? DisplayedCharacterName { get; init; }
    public LiveOrigin? Origin { get; init; }
    public ProduceScenario? ProduceScenario { get; init; }
}

public enum LiveOrigin
{
    Unknown = 0,
    Produce = 1,
    PictureBook = 2,
    Roster = 3,
    BusinessCard = 4,
    Photography = 5,
    MemoryReview = 6,
    PictureBookNonIdol = 7,
    HomeNonIdol = 8,
    TourAprilFoolNonIdol = 9,
    Debug = 999,
}

public enum LiveType
{
    Unknown = 0,
    Normal = 1,
    Panorama = 2,
}

public sealed record MusicPlayerState(
    MusicPlayerTrack? SelectedTrack, MusicPlayerListKind? ListKind, MusicPlayerPlayback? Playback,
    bool? IsShuffle, MusicPlayerRepeatMode? RepeatMode);

public sealed record MusicPlayerTrack(string MusicId, string? MasterTitle, string? Lyricist, string? Composer, string? Arranger)
{
    public string? MasterDisplayTitle { get; init; }
    public string? DisplayedTitle { get; init; }
}

public sealed record MusicPlayerPlayback(
    MusicPlayerPlaybackStatus Status, string? MusicId, string? MasterTitle, float? PositionSeconds, float? DurationSeconds)
{
    public string? MasterDisplayTitle { get; init; }
    public string? DisplayedTitle { get; init; }
    public string? Artist { get; init; }
    public string? Lyricist { get; init; }
    public string? Composer { get; init; }
    public string? Arranger { get; init; }
    public string? Credits { get; init; }
}

public enum MusicPlayerListKind
{
    AllMusic = 0,
    Instrumental = 1,
    Bgm = 2,
    HotList = 3,
    Playlist = 4,
}

public enum MusicPlayerPlaybackStatus
{
    Stopped = 0,
    Playing = 1,
    Paused = 2,
}

public enum MusicPlayerRepeatMode
{
    None = 0,
    Single = 1,
    All = 2,
}

public sealed record GashaSelection(string? Id, string Name);

public sealed record IdolCardDetails(string CardId, string? CardName, string? CharacterId, string? CharacterName);

public sealed record SupportCardDetails(string CardId, string? CardName);

public sealed record ContestSlotDetails(int TeamIndex, int SlotIndex, IdolCardDetails? IdolCard);

public sealed record ContestResult(bool IsWin)
{
    public IReadOnlyList<ContestStageResult>? Stages { get; init; }
}

public sealed record ContestStageResult(
    int StageIndex, bool IsWin, int OwnTotalScore, int RivalTotalScore, int OwnBattleScore, int RivalBattleScore);

public sealed record StoryPlayback(
    string? Title, StoryKind? Kind, string? CharacterId, string? CharacterName, int? DearnessLevel,
    string? StoryId = null, string? EventTitle = null)
{
    public SupportCardDetails? SupportCard { get; init; }
    public StoryProgress? Progress { get; init; }
}

public sealed record StoryProgress(
    double? PositionSeconds, double? DurationSeconds, int? MessageIndex, bool? IsWaiting, bool? IsFastForwarding)
{
    public double? PlaybackSpeed { get; init; }
    public bool? IsPlaying { get; init; }
}

public sealed record IdolStorySelection(string CharacterId, string? CharacterName, string? TabPresenter)
{
    public IdolStoryTab? Tab => TabPresenter switch
    {
        ScreenIds.StoryIdolDearnessTabPage => IdolStoryTab.Dearness,
        ScreenIds.StoryIdolIdolCardTabPage => IdolStoryTab.IdolCard,
        ScreenIds.StoryIdolProduceTabPage => IdolStoryTab.Produce,
        ScreenIds.StoryIdolOthersTabPage => IdolStoryTab.Other,
        _ => null,
    };
}

public enum IdolStoryTab
{
    Dearness,
    IdolCard,
    Produce,
    Other,
}

public sealed record LivePlayback(string? MusicId, string? MasterTitle, string? CharacterId, string? CharacterName, bool? IsPlaybackSuspended)
{
    public string? MasterDisplayTitle { get; init; }
    public string? DisplayedTitle { get; init; }
    public float? PositionSeconds { get; init; }
    public float? DurationSeconds { get; init; }
    public LiveOrigin? Origin { get; init; }
    public ProduceScenario? ProduceScenario { get; init; }
}

public sealed record ProduceProgress(
    string? CharacterId, string? IdolCardId, string? ProduceId,
    int? Status, int? StepType, int? StepNumber, bool? IsInterrupted)
{
    public IdolCardDetails? IdolCard { get; init; }
    public ProduceScenario? Scenario { get; init; }
    public ProduceWeek? Week { get; init; }
    public string? AuditionName { get; init; }
    public string? PreviousAuditionName { get; init; }
    public ProduceUpcomingAudition? NextAudition { get; init; }
    public IReadOnlyList<ProduceAction>? ActionOptions { get; init; }

    public ProducePhase? Phase => Status is { } status && Enum.IsDefined((ProducePhase)status) ? (ProducePhase)status : null;

    public ProduceAction? CurrentAction => Phase == ProducePhase.StepAction && StepType is { } stepType &&
        Enum.IsDefined((ProduceAction)stepType) ? (ProduceAction)stepType : null;
}

public sealed record ProduceScenario(string? GroupId, string? Name, ProduceScenarioKind? Kind, string? DifficultyName);

public sealed record ProduceSetup(string? ProduceId, ProduceScenario? Scenario, IdolCardDetails? IdolCard)
{
    public IReadOnlyList<ProduceSupportCardSlot>? SupportCards { get; init; }
    public IReadOnlyList<ProduceMemorySlot>? Memories { get; init; }
}

public sealed record ProduceSupportCardSlot(int Position, bool IsRental, SupportCardDetails SupportCard);

public sealed record ProduceMemorySlot(int Position, bool IsRental, IdolCardDetails IdolCard);

public sealed record ProduceWeek(int Current, int Total)
{
    public string? Suffix { get; init; }
}

public sealed record ProduceUpcomingAudition(ProduceAuditionKind Kind, int Remaining, ProduceCountdownUnit Unit)
{
    public string? Name { get; init; }
}

public sealed record AuditionResult(ProduceAuditionKind Kind, bool IsWin, int Score);

public sealed record ProduceAuditionClear(ProduceAuditionKind Kind, string? Name);

public sealed record ExamReplayDetails(
    string? ProduceId, ProduceScenario? Scenario, string? CharacterId, string? CharacterName,
    int? StepType, int? Round, string? RoundName, ExamReplayOrigin? Origin);

public enum ExamReplayOrigin
{
    ProducerRanking = 1,
    ProduceScenarioRanking = 2,
}

public enum ProduceCountdownUnit
{
    Unknown,
    Week,
    Day,
}

public enum ProduceAuditionKind
{
    Mid1 = 16,
    Mid2 = 17,
    Final = 18,
}

public enum ProduceScenarioKind
{
    Unknown = 0,
    FirstStar = 1,
    NextIdolAudition = 2,
    HatsuboshiIdolFestival = 3,
}

public enum ProducePhase
{
    Unknown = 0,
    OpeningAdv = 1,
    OpeningCharacterDearnessStory = 2,
    CharacterEventOpening = 3,
    SelectNextStep = 4,
    BeforeAuditionRefresh = 5,
    BeforeStepCharacterEvent = 6,
    BeforeStepSupportCardEvent = 7,
    StepAction = 8,
    AfterStepAuditionCharacterEvent = 9,
    AfterStepCharacterGrowthEvent = 10,
    AfterStepCharacterDearnessStory = 11,
    AfterStepIdolCardEvent = 12,
    AfterStepSupportCardEvent = 13,
    AfterStepCharacterEvent = 14,
    StartBeforeLiveEvaluation = 15,
    EndBeforeLiveEvaluation = 16,
    IdolCardEvent = 17,
    CharacterEventFailure = 18,
    CharacterEventEnding = 19,
    BeforeStepCampaignEvent = 20,
    AfterStepCampaignEvent = 21,
    End = 30,
    Result = 31,
    GuildMission = 32,
    EndingCharacterDearnessStory = 33,
    DearnessBoost = 34,
    Finished = 99,
}

public enum ProduceAction
{
    LessonVocalNormal = 1,
    LessonVocalSp = 2,
    LessonVocalHard = 3,
    LessonDanceNormal = 4,
    LessonDanceSp = 5,
    LessonDanceHard = 6,
    LessonVisualNormal = 7,
    LessonVisualSp = 8,
    LessonVisualHard = 9,
    Event = 10,
    EventActivity = 11,
    EventSchool = 12,
    Shop = 13,
    Refresh = 14,
    Present = 15,
    AuditionMid1 = 16,
    AuditionMid2 = 17,
    AuditionFinal = 18,
    SelfLessonVocalNormal = 19,
    SelfLessonVocalSp = 20,
    SelfLessonDanceNormal = 21,
    SelfLessonDanceSp = 22,
    SelfLessonVisualNormal = 23,
    SelfLessonVisualSp = 24,
    Business = 25,
    EventBusiness = 26,
    FanPresent = 27,
    Customize = 28,
    LegendLessonVocalNormal = 29,
    LegendLessonVocalSp = 30,
    LegendLessonDanceNormal = 31,
    LegendLessonDanceSp = 32,
    LegendLessonVisualNormal = 33,
    LegendLessonVisualSp = 34,
    OpenLessonVocalNormal = 35,
    OpenLessonVocalSp = 36,
    OpenLessonVocalNormalStar = 37,
    OpenLessonVocalSpStar = 38,
    OpenLessonDanceNormal = 39,
    OpenLessonDanceSp = 40,
    OpenLessonDanceNormalStar = 41,
    OpenLessonDanceSpStar = 42,
    OpenLessonVisualNormal = 43,
    OpenLessonVisualSp = 44,
    OpenLessonVisualNormalStar = 45,
    OpenLessonVisualSpStar = 46,
    Interval = 47,
    EventSchoolVocal = 48,
    EventSchoolDance = 49,
    EventSchoolVisual = 50,
}

public enum HomePage
{
    Story = -2,
    Idol = -1,
    Home = 0,
    Pvp = 1,
    Gasha = 2,
}

public enum StoryKind
{
    Main = 0,
    Dearness = 1,
    ProduceCharacter = 2,
    ProduceIdolCard = 3,
    ProduceSupportCard = 4,
    ProduceStepActivityEvent = 5,
    ProduceStepSchoolEvent = 6,
    ProduceCharacterGrowth = 7,
    StoryEvent = 8,
    Character = 9,
    ProduceCharacterCampaign = 10,
    ProduceStepBusinessEvent = 11,
    Refine = 12,
    PrologueDearnessStory = 13,
    Simple = 999,
}
