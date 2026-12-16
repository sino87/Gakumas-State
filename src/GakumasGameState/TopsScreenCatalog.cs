namespace GakumasGameState;

#if GAKUMAS_PROBE
internal static class TopsScreenCatalog
#else
public static class TopsScreenCatalog
#endif
{
    public static GameScreenKind? GetKind(string? presenter) => presenter switch
    {
        ScreenIds.RefinePrepareWindow => GameScreenKind.Unknown,
        ScreenIds.RefineTopScreen => GameScreenKind.TopsTop,
        ScreenIds.RefineMainMemorySelectScreen => GameScreenKind.TopsIdolSelection,
        ScreenIds.RefineSubMemorySelectScreen => GameScreenKind.TopsSubMemorySelection,
        ScreenIds.RefineStartScreen => GameScreenKind.TopsStartConfirmation,
        ScreenIds.RefineDeckTemplateEditScreen => GameScreenKind.TopsDeckEdit,
        ScreenIds.RefineRankingScreen => GameScreenKind.TopsRanking,
        ScreenIds.RefineMissionScreen => GameScreenKind.TopsMissions,
        ScreenIds.RefineResultAnnouncementScreen => GameScreenKind.TopsResultAnnouncement,
        _ => null,
    };

    public static bool IsPreparation(GameScreenKind kind) => kind is
        GameScreenKind.TopsIdolSelection or GameScreenKind.TopsSubMemorySelection or GameScreenKind.TopsStartConfirmation;

    public static bool HasPageTitle(GameScreenKind kind) => kind is GameScreenKind.TopsDeckEdit or GameScreenKind.TopsRanking;
}
