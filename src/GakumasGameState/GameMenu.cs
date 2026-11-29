namespace GakumasGameState;

internal static class GameMenu
{
    public static GameMenuSection? GetSection(GameState state)
    {
        if (state.SceneKind == GameSceneKind.Photography)
            return GameMenuSection.IdolPhotography;
        if (state.SceneKind == GameSceneKind.Live)
            return (state.Live?.Origin ?? state.Screen?.LiveReady?.Origin) switch
            {
                LiveOrigin.Roster => GameMenuSection.Roster,
                LiveOrigin.BusinessCard => GameMenuSection.BusinessCard,
                LiveOrigin.PictureBook or LiveOrigin.Photography => GameMenuSection.LivePhotography,
                _ => null,
            };
        if (state.SceneKind != GameSceneKind.OutGame || state.Screen is not { } screen)
            return null;

        var navigation = screen.GetActiveNavigationStack();
        var section = screen.Presenter == ScreenIds.HomeTopScreen ? null :
            NavigationScope.GetMenuSection(navigation.Count > 0 ? navigation[0] : screen.Presenter);
        if (section == GameMenuSection.IdolDearness || screen.Kind == GameScreenKind.IdolDearnessTop ||
            (section is null && screen.Kind == GameScreenKind.IdolDearnessMap))
            return GameMenuSection.IdolDearness;
        if (section == GameMenuSection.Work || screen.Kind is GameScreenKind.WorkTop or GameScreenKind.WorkSelection)
            return GameMenuSection.Work;

        if (screen.Presenter == ScreenIds.HomeTopScreen && screen.HomePage is not HomePage.Gasha &&
            screen.Overlay?.Id == ScreenIds.HelpOverlay)
            return GameMenuSection.Help;
        return section == GameMenuSection.Photography ? GetPhotographySection(navigation) : section;
    }

    private static GameMenuSection GetPhotographySection(IReadOnlyList<string> stack)
    {
        for (var index = stack.Count - 1; index >= 0; index--)
        {
            switch (stack[index])
            {
                case ScreenIds.PictureBookIdolSelectScreen:
                case ScreenIds.PictureBookLiveSelectScreen:
                    return GameMenuSection.LivePhotography;
                case ScreenIds.PhotographyPrepareStageSelectScreen:
                case ScreenIds.PhotographyPrepareModelListScreen:
                case ScreenIds.PhotographyPrepareMotionListScreen:
                    return GameMenuSection.IdolPhotography;
                case ScreenIds.PhotographyPrepareTopScreen:
                    return GameMenuSection.Photography;
            }
        }

        return GameMenuSection.Photography;
    }
}
