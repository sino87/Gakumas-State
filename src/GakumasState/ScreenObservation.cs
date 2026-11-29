using GakumasGameState;

internal static class ScreenObservation
{
    public static object Capture(GameStateReadResult result)
    {
        var state = result.State;
        var screen = state?.Screen;
        return new
        {
            result.Status,
            result.GameStartedAt,
            SceneKind = state?.SceneKind,
            ScenePresenter = state?.ScenePresenter,
            MenuSection = state?.MenuSection,
            result.Loading,
            Screen = screen is null ? null : new
            {
                screen.Id,
                screen.Kind,
                screen.Title,
                screen.Overlay,
                screen.Path,
                screen.NavigationStack,
                ActiveNavigation = screen.GetActiveNavigationStack(),
            },
        };
    }
}
